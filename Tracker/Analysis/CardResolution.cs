using System.Collections.Immutable;

namespace Furuyoni;

internal static class CardResolution
{
    enum Scope { PendingPlay, Play, Attack, Effect }
    sealed record Frame(Scope Scope,long Id,long Card,long Controller);
    sealed record DamageMarker(long Group,long Reason,long Target,long Card);
    sealed record Segment(long Card,long Controller,long Target);

    internal static ReplayAnalysis Analyze(string hash, ReplayActions log)
    {
        var events = new List<CardEvent>();
        var stack = new List<Frame>();
        var controllers = new Dictionary<long,long>(log.Owners);
        var names = new Dictionary<long,string>(log.Names);
        var basicGroups = log.Actions.Where(a=>a.Type==5 && a.Group!=0).Select(a=>a.Group).ToHashSet();
        DamageMarker? marker = null;
        Segment? segment = null;
        long first=0, last=0;
        int aura=0, life=0;

        CardSide? Side(long player) => player <= 0 || log.LocalPlayer <= 0 ? null :
            player == log.LocalPlayer ? CardSide.Mine : CardSide.Opponent;
        long Controller(long card,long hint) => hint > 0 ? hint : controllers.GetValueOrDefault(card);
        void Flush()
        {
            if (segment!=null && (aura>0 || life>0))
                events.Add(new(first,last,CardEventKind.Damage,Side(segment.Controller),names.GetValueOrDefault(segment.Card),
                    segment.Card,Side(segment.Target),Math.Max(0,aura),Math.Max(0,life)));
            segment=null;
            aura=life=0;
        }
        void Push(Frame frame)
        {
            if (stack.LastOrDefault()?.Card != frame.Card || frame.Scope==Scope.Play) Flush();
            stack.Add(frame);
        }
        void Close(int index)
        {
            if (index<0 || index>=stack.Count) return;
            long card=stack[^1].Card;
            stack.RemoveRange(index,stack.Count-index);
            if (stack.LastOrDefault()?.Card!=card) Flush();
        }
        void Transfer(RecordedAction a)
        {
            if (a.Count<=0 || a.Token!=1) return;
            var current=stack.LastOrDefault();
            bool explicitDamage=marker!=null && marker.Group==a.Group && marker.Reason==a.Reason;
            if (!explicitDamage && (current==null || current.Scope==Scope.PendingPlay ||
                basicGroups.Contains(a.Group) && a.Reason==2)) return;
            // A zero source in an attack marker can still refer to an explicitly sourced attack.
            long card=explicitDamage ? marker!.Card : current!.Card;
            long actor=current?.Card==card ? current.Controller : Controller(card,0);
            if (!explicitDamage && actor<=0) return;
            long target=explicitDamage ? marker!.Target :
                actor == log.LocalPlayer ? log.TokenZones.Values.FirstOrDefault(z=>z.Owner>0 && z.Owner!=actor)?.Owner ?? 0 :
                log.LocalPlayer;
            if (target<=0 || target==actor) return;
            var origin=log.TokenZones.GetValueOrDefault(a.Origin);
            var dest=log.TokenZones.GetValueOrDefault(a.Destination);
            int Change(long type) => checked((int)a.Count) *
                ((origin?.Owner==target && origin.Type==type ? 1 : 0) - (dest?.Owner==target && dest.Type==type ? 1 : 0));
            int da=Change(514), dl=Change(513);
            if (da==0 && dl==0) return;
            var next=new Segment(card,actor,target);
            if (next!=segment) { Flush(); first=a.Index; segment=next; }
            last=a.Index;
            aura+=da;
            life+=dl;
        }

        foreach (var a in log.Actions)
        {
            if (a.Type!=2 && a.Type!=301) marker=null;
            switch (a.Type)
            {
                case 205: // Announce: numeric identity can be revealed before the successful play.
                    Push(new(Scope.PendingPlay,a.Card,a.Card,a.User));
                    if (a.User>0) controllers[a.Card]=a.User;
                    if (log.Version is 0 or 4117 && CardCatalog.Numeric.TryGetValue(a.DataId.ToString(),out var key))
                        names.TryAdd(a.Card,key);
                    break;
                case 206: // Committed play (also emitted for a response).
                    Close(stack.FindLastIndex(f=>f.Scope==Scope.PendingPlay && f.Id==a.Card));
                    long user=Controller(a.Card,a.User);
                    if (user>0) controllers[a.Card]=user;
                    Push(new(Scope.Play,a.Card,a.Card,user));
                    events.Add(new(a.Index,a.Index,CardEventKind.Use,Side(user),names.GetValueOrDefault(a.Card),a.Card));
                    break;
                case 200: case 201: // An attack may be announced again after a response.
                    int attack=stack.FindLastIndex(f=>f.Scope==Scope.Attack && f.Id==a.Attack);
                    if (attack>=0) Close(attack+1);
                    else Push(new(Scope.Attack,a.Attack,a.Source,Controller(a.Source,a.Owner)));
                    break;
                case 202:
                    Close(stack.FindLastIndex(f=>f.Scope==Scope.Attack && f.Id==a.Attack));
                    break;
                case 304:
                    if (stack.LastOrDefault() is not { Scope:Scope.Effect } effect || effect.Card!=a.Card)
                        Push(new(Scope.Effect,a.Card,a.Card,Controller(a.Card,a.Owner)));
                    break;
                case 204:
                    Close(stack.FindLastIndex(f=>f.Scope==Scope.Effect && f.Id==a.Effect));
                    break;
                case 301:
                    long source=a.Source;
                    if (source==0 && a.DamageReason==10000 && stack.LastOrDefault() is {Scope:Scope.Attack} attacking)
                        source=attacking.Card;
                    marker=new(a.Group,a.DamageReason,a.Player,source);
                    break;
                case 2: Transfer(a); break;
                case 1:
                    var from=log.CardZones.GetValueOrDefault(a.Origin);
                    var to=log.CardZones.GetValueOrDefault(a.Destination);
                    // Hand -> face-down zone, paid for a basic action in this group.
                    if (a.Reason==3 && basicGroups.Contains(a.Group) && from?.Type==258 && to?.Type==259 && from.Owner==to.Owner)
                        foreach (long id in a.Cards)
                            events.Add(new(a.Index,a.Index,CardEventKind.BasicActionCover,Side(from.Owner),names.GetValueOrDefault(id),id));
                    if (from?.Type==263 && to?.Type!=263)
                        foreach (long id in a.Cards)
                            Close(stack.FindLastIndex(f=>f.Scope is Scope.Play or Scope.PendingPlay && f.Card==id));
                    break;
                case 11: case 306: // Phase boundary or game end.
                    Flush();
                    stack.Clear();
                    break;
            }
        }
        Flush();
        return new(hash,events.OrderBy(e=>e.Index).ToImmutableArray());
    }
}
