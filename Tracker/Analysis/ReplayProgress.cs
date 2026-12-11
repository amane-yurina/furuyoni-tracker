namespace Furuyoni;

internal sealed class ReplayProgress
{
    readonly HashSet<(long Player,long Group)> rebuilding = [];
    readonly Dictionary<long,int> completed = [];
    long? firstPlayer;
    long? lastTurn;
    bool sawAction;

    internal void Read(MessageReader reader)
    {
        if (reader.Nil()) return;
        int records = reader.ArrayCount();
        for (int i=0;i<records;i++)
            reader.Map(field =>
            {
                if (reader.Nil()) return;
                if (field=="Action") ReadAction(reader);
                else if (field=="GameState") reader.Map(state =>
                {
                    if (state!="BoardStatus") { reader.Skip(); return; }
                    if (reader.Nil()) return;
                    long? turn=null, player=null;
                    reader.Map(key =>
                    {
                        if (reader.Nil()) return;
                        if (key=="Turn") turn=reader.Integer();
                        else if (key=="TurnPlayer") player=reader.Integer();
                        else reader.Skip();
                    });
                    if (turn>0) lastTurn=turn;
                    if (turn==1 && player>0) firstPlayer=player;
                });
                else reader.Skip();
            });
    }

    void ReadAction(MessageReader reader)
    {
        long type=0,reason=0,group=0,player=0;
        reader.Map(key =>
        {
            switch(key)
            {
                case "ActionType": type=reader.Integer(); break;
                case "ActionReason": reason=reader.Integer(); break;
                case "Group": group=reader.Integer(); break;
                case "PlayerId": player=reader.Integer(); break;
                default: reader.Skip(); break;
            }
        });
        sawAction=true;
        var key=(player,group);
        // A reconstruction returns cards (reason 6) or pays life (10003).
        // Only the shuffle completing that player's action group advances the cycle.
        if ((type==1 && reason==6) || (type==2 && reason==10003)) rebuilding.Add(key);
        if (type==3 && rebuilding.Remove(key))
            completed[player]=completed.GetValueOrDefault(player)+1;
    }

    internal bool? WentFirst(long? local) => local>0 && firstPlayer.HasValue ? local==firstPlayer : null;
    internal int? Cycle(long? local) => local is >0 && firstPlayer.HasValue && sawAction ? 1+completed.GetValueOrDefault(local.Value) : null;
    internal long? Turn => lastTurn;
}
