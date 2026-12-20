using System;
using System.Collections.Generic;
using DvMod.HeadsUpDisplay;

internal static class Program
{
    private static int checks;
    private static void Check(bool condition, string text)
    { if (!condition) throw new Exception(text); checks++; }
    private static RailTrack Station(string yard, string name)
    {
        StationController.allStations!.Add(new StationController { stationInfo = new StationInfo { YardID = yard, Name = name } });
        return new RailTrack { Logic = new LogicTrack { ID = new TrackID { yardId = yard, SignIDSubYardPart = "A", SignIDTrackPart = "1M", FullID = yard + "-A-1-M" } } };
    }
    private static Junction Switch(params Junction.Branch[] branches)
        => new Junction { inBranch = new Junction.Branch(new RailTrack()), outBranches = new List<Junction.Branch>(branches) };
    // The driving-list label plus the inspector detail, so both are checked together.
    private static string Name(Junction junction, bool trailing = false, bool set = false)
    {
        var label = NativeJunctionNames.Describe(junction,
            trailing ? junction.outBranches![0].track! : junction.inBranch!.track!, trailing, set, out _, out var detail);
        return label + " | " + detail;
    }
    private static void Drain(int frames = 400)
    { for (var index = 0; index < frames; index++) NativeJunctionNames.Update(); }
    private static void Reset()
    {
        NativeJunctionNames.Reset(); NativeTrackNames.Reset();
        StationController.allStations = new List<StationController>();
    }
    public static void Main()
    {
        Reset();
        var city = Station("CW", "City West");
        city.Logic!.ID.SignIDTrackPart = "1L";
        city.Logic.ID.FullID = "CW-A-01-L";
        NativeTrackNames.Describe(city, out var label, out var code, out var named);
        Check(label == "CW - A1L" && code == "CW-A-01-L" && named, "Station track shows its station code and sign code, retains the full source ID and is marked named");
        city.Logic.ID.SignIDSubYardPart = "E";
        city.Logic.ID.SignIDTrackPart = "8I";
        city.Logic.ID.FullID = "CW-E-08-I";
        NativeTrackNames.Describe(city, out label, out code);
        Check(label == "CW - E8I" && code == "CW-E-08-I", "Inbound track uses the native code with no padded number");
        NativeTrackNames.Describe(new RailTrack { name = "Road 17", Logic = new LogicTrack { ID = new TrackID { Generic = true, FullID = "#Y-#S-17-#T" } } }, out label, out code, out named);
        Check(label == "Road 17" && code == "#Y-#S-17-#T" && !named, "Generic mainlines keep their road names and raw source IDs");
        NativeTrackNames.Describe(new RailTrack { name = "[track diverging]99", Logic = new LogicTrack { ID = new TrackID { Generic = true } } }, out label, out code);
        Check(label == "Diverging track", "Generic junction track source labels become readable");
        NativeTrackNames.Describe(new RailTrack { name = "[track through]82" }, out label, out code);
        Check(label == "Through track", "Through tracks do not show structural brackets or source IDs");
        Check(RouteNaming.FallbackTrackName("[#] Road 20") == "Main line", "Native generic main-line marker has a readable fallback");
        Check(RouteNaming.FallbackTrackName("Road 17") == "Road 17", "An existing meaningful road name is preserved");
        Check(RouteNaming.FallbackTrackName("custom line") == "custom line", "Unknown custom names are preserved instead of guessed");
        Check(RouteNaming.FallbackTrackName("doubletrack-Siding-6-D") == "Siding 6 D", "DoubleTrack siding labels omit provider clutter while preserving unknown native tokens");
        Check(NativeTrackNames.StationName("#Y") == "", "Placeholder yards never claim station identities");
        StationController.allStations = null; NativeTrackNames.Reset();
        Check(NativeTrackNames.StationName("CW") == "", "Station lookup tolerates a scene transition");
        StationController.allStations = new List<StationController>(); Station("CW", "City West");
        Check(NativeTrackNames.StationName("CW") == "City West", "Transient absence does not poison the station-name cache");
        Reset();
        Check(NativeTrackNames.StationName("SW") == "", "An initialized but empty station catalogue has no invented station name");
        Station("SW", "Sawmill");
        Check(NativeTrackNames.StationName("SW") == "Sawmill", "A station added after catalogue initialization can resolve its name");
        StationController.allStations!.Add(new StationController { stationInfo = new StationInfo { YardID = "HB", Name = "" } });
        Check(NativeTrackNames.StationName("HB") == "", "A partially initialized station supplies no name yet");
        StationController.allStations[1].stationInfo!.Name = "Harbour";
        Check(NativeTrackNames.StationName("HB") == "Harbour", "A station whose name populates later does not remain cached as unnamed");

        Reset(); city = Station("CW", "City West"); var sawmill = Station("SW", "Sawmill");
        var forward = new RailTrack { Out = new List<Junction.Branch> { new Junction.Branch(city) } };
        var reverse = new RailTrack { HeadingX = -1, HeadingZ = -10, In = new List<Junction.Branch> { new Junction.Branch(sawmill, false) } };
        var junction = Switch(new Junction.Branch(forward, true), new Junction.Branch(reverse, false));
        Check(Name(junction).Contains("towards ..."), "Collection queues mapping without synchronous graph traversal");
        Check(forward.ConnectionReads == 0 && reverse.ConnectionReads == 0, "Description does not traverse the graph");
        Drain(); var text = Name(junction);
        Check(text.Contains("Switch to CW\nother way -> SW") && text.Contains("set ^ towards CW; not set -> towards SW"), "Both branches show their nearest connected station code, the set one marked, with physical travel-relative arrows");
        Check(forward.ConnectionReads == 1 && reverse.ConnectionReads == 1, "Native first=true goes outward and first=false inward");
        var before = forward.ConnectionReads + reverse.ConnectionReads;
        Name(junction); Drain(); Name(junction);
        Check(before == forward.ConnectionReads + reverse.ConnectionReads, "Completed branch searches are reused across captures");
        junction.selectedBranch = 1;
        text = Name(junction);
        Check(text.Contains("set -> towards SW") && text.Contains("^ towards CW") && text.StartsWith("Switch to SW\nother way ^ CW"), "Switch selection relabels cached options without recrawling");
        Check(!text.Contains("left") && !text.Contains("right"), "Branch order never invents left or right directions");

        junction.selectedBranch = 0; // The changed reverse branch is outside the selected route.
        var replacement = Station("FF", "Food Factory");
        reverse.In = new List<Junction.Branch> { new Junction.Branch(replacement) };
        reverse.Regenerate();
        Check(Name(junction).Contains("towards ...") && !Name(junction).Contains("SW"),
            "An off-route searched track's native regeneration retires cached destination labels immediately");
        Drain();
        Check(Name(junction).Contains("-> towards FF") && !Name(junction).Contains("SW"),
            "Off-route native geometry invalidation resolves the changed branch connection");
        Check(reverse.GeometrySubscribers == 1,
            "Multiple captures share one native invalidation subscription per searched track");
        junction.selectedBranch = 1;

        var harbour = Station("HB", "Harbour");
        junction.outBranches![0] = new Junction.Branch(harbour);
        Check(Name(junction).Contains("towards ..."), "Replacing a root connection invalidates its junction destination cache");
        Drain();
        Check(Name(junction).Contains("^ towards HB") && !Name(junction).Contains("CW"), "A changed native branch replaces stale station labels");
        NativeJunctionNames.Reset();
        Check(reverse.GeometrySubscribers == 0 && forward.GeometrySubscribers == 0,
            "Reset releases all searched-track invalidation subscriptions");
        Check(Name(junction).Contains("towards ..."), "World/geometry reset removes completed native destination searches");

        Reset(); var first = Station("A", "First station"); var later = Station("B", "Later station");
        first.Out = new List<Junction.Branch> { new Junction.Branch(later) };
        junction = Switch(new Junction.Branch(first)); Name(junction); Drain(); text = Name(junction);
        Check(text.Contains("towards A") && !text.Contains("towards B") && first.ConnectionReads == 0, "Each path stops at its first named station");

        Reset(); var a = Station("A", "Alpha"); var b = Station("B", "Beta");
        var split = new RailTrack { Out = new List<Junction.Branch> { new Junction.Branch(a), new Junction.Branch(b) } };
        junction = Switch(new Junction.Branch(split)); Name(junction); Drain();
        Check(Name(junction).Contains("towards A") && !Name(junction).Contains("towards B"), "Equal-distance downstream stations resolve deterministically to one nearest next station");
        junction.inBranch = new Junction.Branch(a, false); Name(junction, true, false); Drain();
        Check(Name(junction, true, false).Contains("Trailing switch - set against you | Junction; trailing, set against you; onward towards A (direction unknown)"), "Trailing travel resolves the in-branch away from the junction without inventing a reversal's side");
        Check(Name(junction, true, true).Contains("set for your route"), "Trailing switch alignment remains explicit");

        Reset(); var loop = new RailTrack(); loop.Out = new List<Junction.Branch> { new Junction.Branch(loop) };
        junction = Switch(new Junction.Branch(loop)); Name(junction); Drain();
        Check(Name(junction).Contains("towards ?") && loop.ConnectionReads == 1, "Directed loop protection terminates without inventing a station");
        Reset(); var back = new RailTrack(); junction = Switch(new Junction.Branch(back)); back.outJunction = junction;
        back.Out = new List<Junction.Branch> { new Junction.Branch(Station("X", "Wrong via original junction")) };
        Name(junction); Drain();
        Check(Name(junction).Contains("towards ?") && back.ConnectionReads == 0, "Returning to the original junction cannot import another branch's destination");

        Reset(); var invalid = new RailTrack { Throw = true }; junction = Switch(new Junction.Branch(invalid));
        Name(junction); Drain();
        Check(Name(junction).Contains("towards ?") && invalid.GeometryReads == 1, "A failed native query is contained and is not retried each frame");
        Reset(); var far = new RailTrack { Length = 50001, Out = new List<Junction.Branch> { new Junction.Branch(Station("F", "Beyond mapping range")) } };
        junction = Switch(new Junction.Branch(far)); Name(junction); Drain();
        Check(Name(junction).Contains("towards ?") && far.ConnectionReads == 0, "Destination search does not cross its explicit 50 km mapping bound");
        Reset(); a = Station("A", "Alpha");
        split = new RailTrack { Out = new List<Junction.Branch> { new Junction.Branch(new RailTrack { Length = double.NaN }), new Junction.Branch(a) } };
        junction = Switch(new Junction.Branch(split)); Name(junction); Drain();
        Check(Name(junction).Contains("towards A?"), "An unresolved nearer connection prevents claiming a proven nearest station");

        CheckNearestAndArrows();
        CheckAlignedTracks();

        Reset(); var chain = new RailTrack(); var current = chain;
        for (var index = 0; index < 4200; index++)
        { var next = new RailTrack { Length = 0 }; current.Length = 0; current.Out = new List<Junction.Branch> { new Junction.Branch(next) }; current = next; }
        current.Out = new List<Junction.Branch> { new Junction.Branch(Station("X", "Beyond work bound")) };
        junction = Switch(new Junction.Branch(chain)); Name(junction); NativeJunctionNames.Update();
        Check(Name(junction).Contains("towards ..."), "Long searches stay incremental after one Update");
        Drain(2000);
        Check(Name(junction).Contains("towards ?") && !Name(junction).Contains("towards X"), "Bounded native work reports unknown instead of claiming full destination coverage");
        Check(chain.ConnectionReads == 1, "Long searches do not revisit their starting track");

        Reset(); junction = new Junction { inBranch = null, outBranches = null, selectedBranch = 4 };
        text = NativeJunctionNames.Describe(junction, new RailTrack(), false, false, out _);
        Check(text == "Switch - setting unknown", "Missing branch metadata produces a human-readable unavailable label");
        Console.WriteLine(checks + " native naming/destination checks passed");
    }

    private static void CheckAlignedTracks()
    {
        Reset();
        RailTrack Road(string part) { var track = Station("GF", "Goods Factory"); track.Logic!.ID.SignIDSubYardPart = "D"; track.Logic.ID.SignIDTrackPart = part; return track; }
        var one = Road("1L"); var two = Road("2S"); var three = Road("3S");
        var lead = new RailTrack();
        var ladder = Switch(new Junction.Branch(two), new Junction.Branch(three));
        ladder.inBranch = new Junction.Branch(lead, false); lead.outJunction = ladder;
        lead.Out = ladder.outBranches;
        var junction = Switch(new Junction.Branch(one), new Junction.Branch(lead));
        Name(junction); Drain();
        Check(Name(junction).StartsWith("Switch to GF-D-1L\nother way ^ GF-D-2S"), "Yard roads are named instead of repeating the station code");
        ladder.selectedBranch = 1;
        Check(Name(junction).Contains("GF-D-3S") && !Name(junction).Contains("GF-D-2S"), "Yard road names follow points further along as currently set");
    }

    private static void CheckNearestAndArrows()
    {
        Reset();
        var far = Station("F", "Far station");
        var near = Station("N", "Near station");
        var longLeg = new RailTrack { Length = 1000, Out = new List<Junction.Branch> { new Junction.Branch(far) } };
        var shortLeg = new RailTrack { Length = 10, Out = new List<Junction.Branch> { new Junction.Branch(near) } };
        var middle = new RailTrack { Length = 10, Out = new List<Junction.Branch> { new Junction.Branch(shortLeg) } };
        var start = new RailTrack { Out = new List<Junction.Branch> { new Junction.Branch(longLeg), new Junction.Branch(middle) } };
        var junction = Switch(new Junction.Branch(start)); Name(junction); Drain();
        Check(Name(junction).Contains("towards N") && !Name(junction).Contains("towards F"),
            "Nearest means rail distance, even when the nearer station takes more track segments");
        Check(far.ConnectionReads == 0 && near.ConnectionReads == 0,
            "Destination search never traverses beyond a named station");

        Reset();
        var shared = Station("S", "Shared station");
        var rival = Station("R", "Rival station");
        longLeg = new RailTrack { Length = 1000, Out = new List<Junction.Branch> { new Junction.Branch(shared) } };
        shortLeg = new RailTrack { Length = 10, Out = new List<Junction.Branch> { new Junction.Branch(shared) } };
        middle = new RailTrack { Length = 10, Out = new List<Junction.Branch> { new Junction.Branch(shortLeg) } };
        var rivalLeg = new RailTrack { Length = 100, Out = new List<Junction.Branch> { new Junction.Branch(rival) } };
        start = new RailTrack { Out = new List<Junction.Branch> { new Junction.Branch(longLeg), new Junction.Branch(middle), new Junction.Branch(rivalLeg) } };
        junction = Switch(new Junction.Branch(start)); Name(junction); Drain();
        Check(Name(junction).Contains("towards S") && !Name(junction).Contains("towards R"),
            "A cheaper route to an already queued track replaces its earlier expensive distance");

        Reset();
        var east = Station("E", "East"); east.HeadingX = 1; east.HeadingZ = 0;
        var west = Station("W", "West"); west.HeadingX = -1; west.HeadingZ = 0;
        junction = Switch(new Junction.Branch(east), new Junction.Branch(west)); Name(junction); Drain();
        Check(Name(junction).Contains("set -> towards E; not set <- towards W"), "Arrows follow native departure geometry rather than branch indices");
        junction.outBranches!.Reverse(); Name(junction); Drain();
        Check(Name(junction).Contains("set <- towards W; not set -> towards E"), "Reordered native branches keep their physical arrows");
        var reverseText = NativeJunctionNames.Describe(junction, junction.inBranch!.track!, false, false, out var resolvedTurn, false);
        Check(reverseText == "Switch to W\nother way <- E", "Reversed approach travel reverses left and right");
        Check(resolvedTurn == RouteTurnDirection.Right, "The graph marker and selected label use the same resolved direction");
        west.HeadingX = 0;
        Check(Name(junction).StartsWith("Switch to W\nother way ") && Name(junction).Contains("; set towards W (direction unknown)"), "Missing native direction gets no invented arrow");

        Reset();
        var home = Station("H", "Home station");
        var homeExit = Station("H", "Home station");
        var next = Station("N", "Next station");
        homeExit.Logic!.ID.SignIDTrackPart = ""; // No signed road here, so the station beyond is named.
        homeExit.Out = new List<Junction.Branch> { new Junction.Branch(next) };
        junction = Switch(new Junction.Branch(homeExit));
        junction.inBranch = new Junction.Branch(home);
        Name(junction); Drain();
        Check(Name(junction).Contains("Home station junction; set ^ towards N"),
            "An in-station junction resolves the next distinct station rather than naming the current yard as its destination");
        NativeJunctionNames.Reset();
        var genericApproach = new RailTrack();
        Name(junction);
        NativeJunctionNames.Describe(junction, genericApproach, true, true, out _);
        Drain();
        Check(Name(junction).Contains("towards N")
            && !NativeJunctionNames.Describe(junction, genericApproach, false, false, out _).Contains("..."),
            "Different approach yards retain independent completed mapping at the same native junction");
        var reads = homeExit.GeometryReads;
        for (var index = 0; index < 4; index++)
        {
            Name(junction);
            NativeJunctionNames.Describe(junction, genericApproach, false, false, out _);
            Drain();
        }
        Check(homeExit.GeometryReads == reads, "Alternating approach yards reuse their maps instead of cancelling and restarting searches");
        homeExit.Logic.ID.SignIDTrackPart = "1M";
        Check(Name(junction).StartsWith("Switch to H-A-1M"), "A switch inside the yard names the signed road it leads to");
    }
}
