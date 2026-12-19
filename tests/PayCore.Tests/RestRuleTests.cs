using System;

internal static class RestRuleTests
{
    public static void Run()
    {
        // Alone: the game's own speed, whatever it is.
        Assert(RestRule.Want(false, 40f, false, true, 40f, 1f) == 40f, "alone, sleeping keeps the game's speed");
        Assert(RestRule.Want(false, 8f, false, false, 1f, 1f) == 8f, "alone, crafting keeps the game's speed");

        // Co-op: nobody fast-forwards the others unless everyone rests.
        Assert(RestRule.Want(true, 40f, false, true, 40f, 1f) == 1f, "the host asleep alone does not skip time");
        Assert(RestRule.Want(true, 8f, false, false, 1f, 1f) == 1f, "the host crafting does not skip time");
        Assert(RestRule.Want(true, 1f, false, false, 1f, 60f) == 1f, "a guest waiting alone does not skip time");
        Assert(RestRule.Want(true, 0.5f, false, false, 1f, 1f) == 0.5f, "a slow-down (card game) is kept");

        // Everyone resting: the fastest resting speed.
        Assert(RestRule.Want(true, 40f, true, true, 40f, 1f) == 40f, "everyone asleep: the host's sleep speed");
        Assert(RestRule.Want(true, 40f, true, true, 40f, 60f) == 60f, "everyone resting: a faster guest wait wins");
        Assert(RestRule.Want(true, 1f, true, true, 1f, 1f) == 1f, "everyone in bed but nobody asleep yet: normal");
        Assert(RestRule.Want(true, 8f, true, false, 8f, 30f) == 30f, "a host factor that is not rest does not count");

        Assert(RestRule.AllResting(3, 3) && !RestRule.AllResting(2, 3) && !RestRule.AllResting(0, 0), "all resting counts every player");
        Assert(RestRule.NightOver(true, false) && !RestRule.NightOver(true, true) && !RestRule.NightOver(false, false), "the night ends when someone gets up during the skip");

        Assert(!RestRule.PassOutOver(100f, 100f + RestRule.PassOutSeconds - 1f), "a passed-out player stays down for the full time");
        Assert(RestRule.PassOutOver(100f, 100f + RestRule.PassOutSeconds), "a passed-out player comes to after the full time");
        Assert(!RestRule.PassOutOver(-1f, 1000f), "no pass-out, no wake");

        bool on; string name;
        Assert(PauseWire.ParseRequest(PauseWire.Request(true), out on) && on, "pause request round trip");
        Assert(PauseWire.ParseRequest(PauseWire.Request(false), out on) && !on, "resume request round trip");
        Assert(!PauseWire.ParseRequest("PAUSEREQ|2", out on) && !PauseWire.ParseRequest("PAUSEREQ|11", out on), "bad requests are refused");
        Assert(PauseWire.ParseState(PauseWire.Announce(true, "LordBoi"), out on, out name) && on && name == "LordBoi", "pause state round trip");
        Assert(PauseWire.ParseState(PauseWire.Announce(false, "a|b"), out on, out name) && !on && name == "a_b", "names cannot break the message");
        Assert(!PauseWire.ParseState("PAUSE|1", out on, out name) && !PauseWire.ParseState("PAUSE|1|x|y", out on, out name), "bad states are refused");
        Assert(PauseWire.Clean("") == "someone" && PauseWire.Clean(new string('x', 60)).Length == PauseWire.MaxName, "names are bounded");
        Assert(!PauseWire.Stale(10f, 10f + PauseWire.StaleSeconds) && PauseWire.Stale(10f, 10.1f + PauseWire.StaleSeconds), "a silent host lets the pause go");

        int dmg, typ; float[] dir, pt;
        string brk = WorldBreakWire.Break("Open Sewer Tenement", "ab-12", 40, 2, new[] { 1f, 0f, -0.5f }, new[] { 10.25f, 2f, -3f });
        Assert(WorldBreakWire.ParseBreak(brk.Split('|'), out dmg, out typ, out dir, out pt) && dmg == 40 && typ == 2 && dir[2] == -0.5f && pt[0] == 10.25f, "a break round trips");
        Assert(!WorldBreakWire.ParseBreak("a|BR|g|1|0|1|2|3|4|5".Split('|'), out dmg, out typ, out dir, out pt), "a short break is refused");
        Assert(!WorldBreakWire.ParseBreak("a|BR|g|-1|0|1|2|3|4|5|6".Split('|'), out dmg, out typ, out dir, out pt), "a negative break is refused");
        Assert(!WorldBreakWire.ParseBreak("a|BR|g|1|0|NaN|2|3|4|5|6".Split('|'), out dmg, out typ, out dir, out pt), "a NaN break is refused");
        Assert(WorldBreakWire.ParseTaken(WorldBreakWire.Taken("Area", "fire-axe-1").Split('|')), "a take round trips");
        Assert(!WorldBreakWire.GuidOk("") && !WorldBreakWire.GuidOk(new string('g', 81)) && !WorldBreakWire.GuidOk("a|b"), "bad ids are refused");

        HeldWire.Hand r = new HeldWire.Hand { ItemId = 1234, Bone = "mixamorig:RightHand" };
        r.Pos[1] = 0.05f; r.Rot[3] = 0.7071f; r.Rot[0] = 0.7071f;
        HeldWire.Hand rr, ll;
        Assert(HeldWire.ParseHeld(HeldWire.Held(r, new HeldWire.Hand()), out rr, out ll) && rr.Same(r) && ll.Empty, "a held item round trips");
        var down = new System.Collections.Generic.List<string>();
        var stillUp = new System.Collections.Generic.List<string>();
        string bedList = BedWire.List(new[] { "LordBoi" }, new[] { "Aru|evil,x" });
        Assert(BedWire.ParseList(bedList, down, stillUp) && down.Count == 1 && down[0] == "LordBoi" && stillUp.Count == 1 && stillUp[0] == "Aru_evil_x", "the bed list round trips and names cannot break it");
        Assert(!BedWire.AllReady(1, 2) && BedWire.AllReady(2, 2) && !BedWire.AllReady(1, 1) && !BedWire.AllReady(0, 0), "everyone sleeps only when every player of two or more lies down");
        Assert(BedWire.ParseList(BedWire.List(new string[0], new[] { "A", "B" }), down, stillUp) && down.Count == 0 && stillUp.Count == 2, "an empty bed list clears the invitation");
        Assert(!BedWire.ParseList("BEDL|a", down, stillUp) && !BedWire.ParseList("BEDS|1|2|x", down, stillUp), "a broken bed list is refused");
        HeldWire.Beam lh, lhead;
        int lp;
        Assert(HeldWire.ParseLights(HeldWire.Lights(new HeldWire.Beam { Range = 6f, Angle = 55f, Intensity = 1.5f }, null, -30), out lh, out lhead, out lp)
            && lh != null && lh.Range == 6f && lh.Angle == 55f && lhead == null && lp == -30, "a lit flashlight round trips");
        Assert(HeldWire.ParseLights(HeldWire.Lights(null, null, 200), out lh, out lhead, out lp) && lh == null && lhead == null && lp == 89, "lights off round trip, pitch clamped");
        Assert(!HeldWire.ParseLights("LGT|999,55,1|-|0", out lh, out lhead, out lp) && !HeldWire.ParseLights("LGT|6,55|-|0", out lh, out lhead, out lp), "bad beams are refused");
        var lamps = new System.Collections.Generic.List<LampWire.Entry>();
        string lampArea; bool lampBatch;
        string guidKey = LampWire.SafeKey("bc26faaf-49fc-434f-bdea-abede2fc06e6");
        string pathKey = LampWire.SafeKey("p:CandleLight:Scene#0/Table#1/Candle,|;#0/");
        Assert(guidKey == "bc26faaf-49fc-434f-bdea-abede2fc06e6" && pathKey.StartsWith("h") && pathKey.Length == 17 && LampWire.SafeKey(null) == null, "lamp keys: GUIDs kept, paths hashed");
        Assert(LampWire.Parse(LampWire.One("Open Sewer Tenement", "PW", guidKey, 1), out lampArea, out lampBatch, lamps) && !lampBatch && lampArea == "Open Sewer Tenement" && lamps.Count == 1 && lamps[0].Kind == "PW" && lamps[0].State == 1, "a lamp change round trips");
        var many = new System.Collections.Generic.List<LampWire.Entry>();
        for (int i = 0; i < 80; i++) many.Add(new LampWire.Entry { Kind = i % 2 == 0 ? "MS" : "CL", Key = LampWire.SafeKey("key" + i + "/x"), State = i % 2 == 0 ? 3 : 1 });
        var chunks = LampWire.Batch("Area", many);
        int lampsBack = 0;
        foreach (string chunk in chunks) { Assert(System.Text.Encoding.UTF8.GetByteCount(chunk) <= LampWire.MaxText && LampWire.Parse(chunk, out lampArea, out lampBatch, lamps) && lampBatch, "a lamp batch chunk parses"); lampsBack += lamps.Count; }
        Assert(chunks.Count > 1 && lampsBack == 80, "a big lamp batch splits into chunks and keeps every lamp");
        Assert(!LampWire.Parse("A|PW|k|2", out lampArea, out lampBatch, lamps) && !LampWire.Parse("A|XX|k|1", out lampArea, out lampBatch, lamps) && !LampWire.Parse("A|PW|bad key|1", out lampArea, out lampBatch, lamps)
            && !LampWire.Parse("A|MS|k|64", out lampArea, out lampBatch, lamps) && !LampWire.Parse("A|LB|PW,k", out lampArea, out lampBatch, lamps), "bad lamp messages are refused");
        // An axe like the game's: 0.54 m along x, a wide head at -x reaching out to -z, a thin handle at +x.
        var axe = new System.Collections.Generic.List<float[]>();
        for (int i = 0; i <= 40; i++) { float x = -0.272f + 0.544f * i / 40f; axe.Add(new[] { x, 0.015f, 0.016f }); axe.Add(new[] { x, -0.015f, -0.016f }); }
        for (int i = 0; i <= 10; i++) { float x = -0.272f + 0.08f * i / 10f; axe.Add(new[] { x, 0f, -0.121f }); axe.Add(new[] { x, 0f, 0.033f }); }
        GripMath.Grip axeGrip;
        Assert(GripMath.Find(axe, out axeGrip) && axeGrip.Along[0] == -1f && Math.Abs(axeGrip.At[0] - 0.2176f) < 0.001f && Math.Abs(axeGrip.At[2]) < 0.001f && axeGrip.Blade[2] == -1f,
            "an axe is gripped near the handle end, pointing at its head, blade toward the side the head reaches");
        var flipped = new System.Collections.Generic.List<float[]>();
        foreach (float[] p in axe) flipped.Add(new[] { p[1], -p[0], p[2] });
        GripMath.Grip flipGrip;
        Assert(GripMath.Find(flipped, out flipGrip) && flipGrip.Along[1] == 1f && flipGrip.At[1] < -0.2f, "the grip follows the long axis whichever way it lies");
        var box = new System.Collections.Generic.List<float[]>();
        for (int i = 0; i < 8; i++) box.Add(new[] { (i & 1) * 0.3f, ((i >> 1) & 1) * 0.25f, ((i >> 2) & 1) * 0.2f });
        GripMath.Grip none;
        Assert(!GripMath.Find(box, out none) && !GripMath.Find(null, out none), "a squat item has no grip (it is held by the middle)");
        // A pickaxe lying tilted in its model, as the first-person copy did (0.71 m handle along y, a 0.34 m crossbar head
        // at +y), turned 50 degrees about z and 35 about x: its axis-aligned box is no longer long and thin.
        var pick = new System.Collections.Generic.List<float[]>();
        for (int i = 0; i <= 40; i++) { float y = -0.355f + 0.71f * i / 40f; pick.Add(new[] { 0.015f, y, 0.015f }); pick.Add(new[] { -0.015f, y, -0.015f }); }
        for (int i = 0; i <= 20; i++) { float x = -0.17f + 0.34f * i / 20f; pick.Add(new[] { x, 0.33f, 0.02f }); pick.Add(new[] { x, 0.35f, -0.02f }); }
        double az = 50 * Math.PI / 180, ax = 35 * Math.PI / 180;
        Func<float[], float[]> tilt = p =>
        {
            double x1 = p[0] * Math.Cos(az) - p[1] * Math.Sin(az), y1 = p[0] * Math.Sin(az) + p[1] * Math.Cos(az), z1 = p[2];
            return new[] { (float)x1, (float)(y1 * Math.Cos(ax) - z1 * Math.Sin(ax)), (float)(y1 * Math.Sin(ax) + z1 * Math.Cos(ax)) };
        };
        var tilted = new System.Collections.Generic.List<float[]>();
        foreach (float[] p in pick) tilted.Add(tilt(p));
        float[] tmn = { 9f, 9f, 9f }, tmx = { -9f, -9f, -9f };
        foreach (float[] p in tilted) for (int k = 0; k < 3; k++) { tmn[k] = Math.Min(tmn[k], p[k]); tmx[k] = Math.Max(tmx[k], p[k]); }
        float[] text = { tmx[0] - tmn[0], tmx[1] - tmn[1], tmx[2] - tmn[2] };
        Array.Sort(text);
        Assert(text[2] < GripMath.MinRatio * text[1], "the tilted pickaxe's box is not long and thin (so the box test alone fails)");
        GripMath.Grip pickGrip, tiltGrip;
        Assert(GripMath.Find(pick, out pickGrip) && pickGrip.Along[1] == 1f && Math.Abs(pickGrip.At[1] + 0.284f) < 0.002f, "an upright pickaxe is gripped near the handle's end, pointing at its head");
        float[] wantAt = tilt(pickGrip.At), wantAlong = tilt(pickGrip.Along);
        Assert(GripMath.Find(tilted, out tiltGrip)
            && Math.Abs(tiltGrip.At[0] - wantAt[0]) < 0.02f && Math.Abs(tiltGrip.At[1] - wantAt[1]) < 0.02f && Math.Abs(tiltGrip.At[2] - wantAt[2]) < 0.02f
            && tiltGrip.Along[0] * wantAlong[0] + tiltGrip.Along[1] * wantAlong[1] + tiltGrip.Along[2] * wantAlong[2] > 0.99f
            && Math.Abs(tiltGrip.Blade[0] * tiltGrip.Along[0] + tiltGrip.Blade[1] * tiltGrip.Along[1] + tiltGrip.Blade[2] * tiltGrip.Along[2]) < 0.01f,
            "a tilted long tool is still gripped at the handle end and points at its head (principal axes)");
        // The puppet's right hand as measured in game (hand-bone space, origin at the wrist).
        float[] index = { -0.007f, 0.096f, 0.029f }, middle = { -0.008f, 0.099f, 0.006f }, pinky = { 0.006f, 0.096f, -0.033f }, thumb = { 0.012f, 0.028f, 0.024f };
        float[] palm;
        Assert(GripMath.Palm(index, middle, pinky, thumb, out palm) && Math.Abs(palm[0] - 0.02f) < 0.006f && Math.Abs(palm[1] - 0.075f) < 0.005f && Math.Abs(palm[2]) < 0.008f,
            "the grip sits in the palm, toward the fingers and out to the thumb's side, not at the wrist");
        foreach (int axis in new[] { 0, 1, 2 })
        {
            Func<float[], float[]> mirror = v => { float[] m = (float[])v.Clone(); m[axis] = -m[axis]; return m; };
            float[] mirrored;
            Assert(GripMath.Palm(mirror(index), mirror(middle), mirror(pinky), mirror(thumb), out mirrored)
                && Math.Abs(mirrored[0] - mirror(palm)[0]) < 1e-5f && Math.Abs(mirrored[1] - mirror(palm)[1]) < 1e-5f && Math.Abs(mirrored[2] - mirror(palm)[2]) < 1e-5f,
                "a mirrored hand (the left one) gets the mirrored grip, whichever axis its bones are mirrored on (" + axis + ")");
        }
        Assert(GripMath.Palm(index, null, pinky, thumb, out palm) && Math.Abs(palm[1] - 0.072f) < 0.005f, "without a middle knuckle the grip still sits in the palm");
        Assert(!GripMath.Palm(index, middle, null, thumb, out palm) && !GripMath.Palm(index, middle, pinky, null, out palm) && !GripMath.Palm(index, index, index, thumb, out palm),
            "a hand without its pinky, thumb, or with every knuckle in one place has no palm (the fallback is used)");
        Assert(GripMath.UseFirstPerson(new[] { "axe_001" }, new[] { "crowbar" }) && GripMath.UseFirstPerson(new string[0], new[] { "pickaxe_001" }),
            "a third-person model showing another tool, or no mesh, is replaced by the first-person meshes");
        Assert(!GripMath.UseFirstPerson(new[] { "axe_001" }, new[] { "axe_001" }) && !GripMath.UseFirstPerson(new[] { "a", "b" }, new[] { "c", "b" }) && !GripMath.UseFirstPerson(new string[0], new string[0]),
            "a third-person model sharing a mesh with the first-person one, or no first-person mesh at all, is kept");
        // A 48-minute day: 30 game seconds pass each real second, so a craft is cut to 300 game seconds (10 real seconds).
        Assert(CraftPaceMath.GameSecondsIn(10f, 48f) == 300 && CraftPaceMath.Cut(3 * 3600, 48f) == 300, "a three-hour craft is cut to the game time of 10 real seconds");
        Assert(CraftPaceMath.Cut(120, 48f) == 120 && CraftPaceMath.Cut(3600, 0f) == 3600 && CraftPaceMath.Cut(3600, float.NaN) == 3600, "a short craft or an unknown day length is left alone");
        Assert(PausePolicy.StuckAtZero(true, true, false, false, false, 2f), "a co-op game at speed 0 for no reason is put back to running");
        Assert(!PausePolicy.StuckAtZero(true, true, true, false, false, 9f) && !PausePolicy.StuckAtZero(true, true, false, true, false, 9f) && !PausePolicy.StuckAtZero(true, true, false, false, true, 9f)
            && !PausePolicy.StuckAtZero(false, true, false, false, false, 9f) && !PausePolicy.StuckAtZero(true, true, false, false, false, 0.5f), "the shared pause, loading, saving, solo play and a brief 0 are left alone");
        Assert(LaunchArgs.LobbyFrom(new[] { "Obenseuer.exe", "+connect_lobby", "109775241234567890" }) == 109775241234567890UL
            && LaunchArgs.LobbyFrom(new[] { "x", "+connect_lobby 109775241234567891" }) == 109775241234567891UL, "a Steam invite launch names its lobby, as one argument or two");
        Assert(LaunchArgs.LobbyFrom(new[] { "x" }) == 0UL && LaunchArgs.LobbyFrom(new[] { "x", "+connect_lobby" }) == 0UL && LaunchArgs.LobbyFrom(new[] { "x", "+connect_lobby", "abc" }) == 0UL
            && LaunchArgs.LobbyFrom(null) == 0UL, "a plain launch or a broken lobby id joins nothing");
        int smoked;
        Assert(HeldWire.ParseSmoke(HeldWire.Smoke(11570), out smoked) && smoked == 11570, "a smoke round trips");
        Assert(!HeldWire.ParseSmoke("SMK|-1", out smoked) && !HeldWire.ParseSmoke("SMK|x", out smoked) && !HeldWire.ParseSmoke("SND|1|use|a", out smoked), "bad smokes are refused");
        HeldWire.Hand auto = new HeldWire.Hand { ItemId = 12790, Bone = "*" };
        Assert(HeldWire.ParseHeld(HeldWire.Held(auto, null), out rr, out ll) && rr.Bone == "*" && rr.ItemId == 12790 && rr.Scale[0] == 1f, "a centred item round trips");
        Assert(HeldWire.ParseHeld(HeldWire.Held(null, null), out rr, out ll) && rr.Empty && ll.Empty, "empty hands round trip");
        Assert(!HeldWire.ParseHeld("HELD|1,a,0,0,0,0,0,0,1,1,1;-1", out rr, out ll), "a short hand is refused");
        Assert(!HeldWire.ParseHeld("HELD|1,a,9,0,0,0,0,0,1,1,1,1;-1", out rr, out ll), "an item far from the hand is refused");
        HeldWire.Hand odd = new HeldWire.Hand { ItemId = 5, Bone = "a,b;c|d" };
        Assert(HeldWire.ParseHeld(HeldWire.Held(odd, null), out rr, out ll) && rr.Bone == "a_b_c_d", "bone names cannot break the message");
        int sid; string kind, clip;
        Assert(HeldWire.ParseSound(HeldWire.Sound(77, "hold", "guitar_chord_3"), out sid, out kind, out clip) && sid == 77 && kind == "hold" && clip == "guitar_chord_3", "a guitar note round trips");
        Assert(!HeldWire.ParseSound("SND|77|boom|x", out sid, out kind, out clip) && !HeldWire.ParseSound("SND|-1|use|x", out sid, out kind, out clip), "bad sounds are refused");

        var book = new System.Collections.Generic.Dictionary<string, SpotBook.Spot>();
        book["fbe0"] = new SpotBook.Spot { Scene = "Open Sewer Tenement", X = 12.5f, Y = -3f, Z = 101.25f, Yaw = 270f };
        book["bad|id"] = new SpotBook.Spot { Scene = "x" };
        var back = SpotBook.Parse(SpotBook.Write(book));
        Assert(back.Count == 1 && back["fbe0"].Scene == "Open Sewer Tenement" && back["fbe0"].Z == 101.25f && back["fbe0"].Yaw == 270f, "a spot round trips and bad ids are dropped");
        Assert(SpotBook.Parse("a|b|1|2|3\nx|y|NaN|0|0|0\n\n").Count == 0, "broken spot lines are ignored");

        Assert(RestRule.AloneSeconds == 60f && RestRule.AloneSeconds < RestRule.PassOutSeconds, "sleeping alone takes a real minute");
        Assert(RestRule.Left(-1f, 500f, 60f) == 0f, "nobody asleep, nothing left");
        Assert(RestRule.Left(500f, 500f, 60f) == 60f && RestRule.Left(500f, 545f, 60f) == 15f, "the rest of the minute");
        Assert(RestRule.Left(500f, 700f, 60f) == 0f && RestRule.Left(500f, 490f, 60f) == 60f, "never below zero or above the length");

        Assert(UpgradeKeep.Keep(true, true, true, true, true, 1, 1, false, false), "a part that is already as the host has it stays");
        Assert(!UpgradeKeep.Keep(false, true, true, true, true, 1, 1, false, false), "the game's own changes always rebuild");
        Assert(!UpgradeKeep.Keep(true, false, true, true, true, 1, 1, false, false), "a part nobody remembers is rebuilt");
        Assert(!UpgradeKeep.Keep(true, true, false, true, true, 1, 1, false, false), "a removed part is rebuilt");
        Assert(!UpgradeKeep.Keep(true, true, true, false, true, 1, 1, false, false), "a part from another load is rebuilt");
        Assert(!UpgradeKeep.Keep(true, true, true, true, false, 1, 1, false, false), "another look is rebuilt");
        Assert(!UpgradeKeep.Keep(true, true, true, true, true, 1, 2, false, false), "another level is rebuilt");
        Assert(!UpgradeKeep.Keep(true, true, true, true, true, 1, 1, false, true) && !UpgradeKeep.Keep(true, true, true, true, true, 1, 1, true, false), "starting or ending the building work is rebuilt");

        Assert(JoinStages.Of(false, false, false, false, false, false, false, false, false) == JoinStages.Step.None, "not joining shows nothing");
        Assert(JoinStages.Of(true, false, false, false, false, false, false, false, false) == JoinStages.Step.Asking, "asked, no answer yet");
        Assert(JoinStages.Of(true, true, false, false, false, false, false, false, false) == JoinStages.Step.HostSaving, "accepted, the host saves");
        Assert(JoinStages.Of(true, true, true, false, false, false, false, false, false) == JoinStages.Step.Receiving, "the world is on its way");
        Assert(JoinStages.Of(false, false, false, true, false, false, false, false, false) == JoinStages.Step.Unpacking, "unpacking the world");
        Assert(JoinStages.Of(false, false, false, false, true, false, false, false, false) == JoinStages.Step.LoadingArea, "loading the area");
        Assert(JoinStages.Of(false, false, false, false, true, true, false, false, false) == JoinStages.Step.SettingUp, "the area is in, the save is set up");
        Assert(JoinStages.Of(false, false, false, false, false, false, true, true, false) == JoinStages.Step.Arriving, "loaded, waiting to be placed");
        Assert(JoinStages.Of(false, false, false, false, false, false, true, false, false) == JoinStages.Step.None, "in the world, the screen goes");
        Assert(JoinStages.Of(false, false, false, false, true, false, false, false, true) == JoinStages.Step.None, "a trip with the host has its own screen");
        Assert(JoinStages.Names.Length == 7 && JoinStages.Clock(59.9f) == "59 s" && JoinStages.Clock(125f) == "2:05", "step names and clock");
        float last = 0f;
        for (int k = 0; k < JoinStages.Names.Length; k++)
        {
            JoinStages.Step at = (JoinStages.Step)k;
            float begin = JoinStages.Overall(at, 0f, 0f), mid = JoinStages.Overall(at, -1f, 600f), end = JoinStages.Overall(at, 1f, 0f);
            Assert(begin >= last - 1e-5f && begin < mid && mid < end && end <= 1f, "the bar only moves on: " + at);
            last = end;
        }
        Assert(Math.Abs(last - 1f) < 1e-4f && JoinStages.Overall(JoinStages.Step.Asking, 0f, 0f) == 0f, "the bar runs from empty to full");
        Assert(JoinStages.Guess(1e6f, 3f) < 0.93f && JoinStages.Guess(0f, 3f) == 0f, "a guessed step never looks done");
        Assert(JoinStages.Megabytes(0.5f, 3145728) == "1.5 of 3.0 MB" && JoinStages.Megabytes(0.5f, 0) == "", "received megabytes");
    }

    private static void Assert(bool ok, string message)
    {
        if (!ok) throw new Exception(message);
    }
}
