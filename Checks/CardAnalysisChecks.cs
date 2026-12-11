using Furuyoni;

internal static class CardAnalysisChecks
{
    internal static void Run(Game[] drafts)
    {
        var analyzer = new ReplayAnalyzer();
        var matches = drafts.Select(analyzer.Analyze).ToArray();
        var replay = drafts.Single(g=>g.MyCandidates=="1,4,5");
        var result = analyzer.Analyze(replay);
        Check(ReferenceEquals(result,matches.Single(m=>m.Hash==replay.Hash)),"read-through match cache");
        foreach (var game in drafts)
        {
            var analysis=analyzer.Analyze(game);
            var first=game.MyCandidates=="1,4,5";
            Check(analysis.Events.Count(e=>e.Kind==CardEventKind.Use)==(first?28:30),"real committed plays");
            Check(analysis.Events.Count(e=>e.Kind==CardEventKind.BasicActionCover)==(first?12:10),"real basic-action covers");
        }
        Check(result.Events.Count(e=>e.Index is >=78 and <=81 && e.Kind==CardEventKind.Use && e.InstanceId==72)==1,
            "response counted as one play");
        var hit=result.Events.Single(e=>e.Index==95 && e.Kind==CardEventKind.Damage);
        Check(hit is { CardKey:"na_07_shinra_o_n_3", Side:CardSide.Opponent, Target:CardSide.Mine, Life:1, Aura:0 },
            "real response resolves before opponent card 92 deals one life");
        Check(result.Unidentified.Any(e=>e.Index==25 && e.Kind==CardEventKind.BasicActionCover),"private cover retained as unknown");
        Check(result.Events.Any(e=>e.Index==202 && e.Kind==CardEventKind.Damage && e.InstanceId==97 && e.Aura==1),
            "non-attack effect takes one aura by token transfer");

        var log = new ReplayActions { LocalPlayer=1 };
        log.Names[10]="attack";
        log.Names[20]="response";
        log.TokenZones[1]=new(1,514); log.TokenZones[2]=new(2,514); log.TokenZones[3]=new(2,513);
        log.CardZones[4]=new(1,258); log.CardZones[5]=new(1,259); log.CardZones[6]=new(2,263);
        void Add(RecordedAction a) { a.Index=log.Actions.Count; log.Actions.Add(a); }
        void Move(int from,int to,int amount) => Add(new(){Type=2,Origin=from,Destination=to,Count=amount,Token=1});
        Add(new(){Type=206,User=1,Card=10});
        Move(2,0,3); Move(0,2,1); Move(3,0,1);
        Add(new(){Type=205,User=2,Card=20});
        Move(3,0,1); // Paying for a response is not damage by the suspended attack.
        Add(new(){Type=206,User=2,Card=20});
        Move(1,0,2);
        Add(new(){Type=1,Origin=6,Destination=5,Cards=[20]});
        Move(2,0,1);
        Add(new(){Type=11});
        Move(1,0,9);
        Add(new(){Type=1,Group=8,Reason=3,Origin=4,Destination=5,Cards=[10,-1]});
        Add(new(){Type=5,Group=8});
        Add(new(){Type=1,Reason=7,Origin=4,Destination=5,Cards=[10]});
        var test=CardResolution.Analyze("test",log);
        Check(test.Totals.Rank(CardSide.Mine,CardMetric.Damage).Single() is { Aura:3, Life:1, Uses:1, Covers:1 },
            "net per resource, multi-hit, response suspension and cost-only cover");
        Check(test.Totals.Rank(CardSide.Opponent,CardMetric.Aura).Single() is { Aura:2, Life:0, Uses:1 } &&
            !test.Totals.Rank(CardSide.Opponent,CardMetric.Life).Any(),"received-damage rankings");
        log.LocalPlayer=2;
        var reversed=CardResolution.Analyze("reversed",log);
        Check(reversed.Totals.Rank(CardSide.Opponent,CardMetric.Damage).Single().Value(CardMetric.Damage)==4,"perspective swap");
        Check(CardStatistics.Aggregate([test,test]).Cards.SequenceEqual(test.Totals.Cards),"duplicate replay counted once");
    }

    static void Check(bool value,string label)
    {
        if (!value) throw new InvalidOperationException(label);
        Console.WriteLine("PASS " + label);
    }
}
