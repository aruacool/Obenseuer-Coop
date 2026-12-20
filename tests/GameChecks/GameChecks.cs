using System;
using System.Collections;
using System.Reflection;
using System.Runtime.Serialization;
using System.Collections.Generic;

// Exercise the compiled mod with the installed game's actual managed field and enum types.
class GameChecks
{
    const BindingFlags All = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    static Assembly mod, game;
    static int failed;
    static void Check(bool ok, string label)
    {
        if (!ok) failed++;
        Console.WriteLine((ok ? "PASS " : "FAIL ") + label);
    }
    static object Call(string type, string method, params object[] args)
    {
        return mod.GetType(type).GetMethod(method, All).Invoke(null, args);
    }
    static object Blank(Type type)
    {
        return FormatterServices.GetUninitializedObject(type);
    }
    static void Set(object o, string name, object value)
    {
        o.GetType().GetField(name, All).SetValue(o, value);
    }
    static void Dialogue()
    {
        Type talk = game.GetType("InteractableTalk");
        object npc = Blank(talk);
        object trigger = Blank(talk.GetField("conversationTrigger", All).FieldType);
        Set(trigger, "conversation", "Market/Start");
        Set(npc, "conversationTrigger", trigger);
        Func<string,string> title = script => (string)Call("QuestTalkScan","TitleOf",npc,script);
        Check(title("") == "Market/Start", "normal interaction reads the installed game's trigger");
        Check(title("Market/Return") == "Market/Return", "scripted title overrides the NPC default");
    }
    static void Quest()
    {
        Type controller = game.GetType("TaskController");
        Type guest = mod.GetType("QuestGuest");
        guest.GetField("syncSent",All).SetValue(null,true);
        Call("QuestGuest","OnState","QSTATE|R99|W|1|rent||1|0|0");
        Check(!(bool)guest.GetField("syncSent",All).GetValue(null) &&
              (int)guest.GetField("lastAppliedRev",All).GetValue(null) == 0,
              "an early quest snapshot stays retryable before the task controller exists");
        object ctl = Blank(controller);
        controller.GetField("instance", All).SetValue(null, ctl);
        Set(ctl, "activeObjectives", new List<string>());
        Set(ctl, "completedObjectives", new List<string> {"rent_key"});
        object msg = Blank(mod.GetType("QuestMsg"));
        Set(msg,"ReqId",7); Set(msg,"TaskId","rent"); Set(msg,"ObjectiveId","key"); Set(msg,"Sub","OBJDONE");
        Check((string)Call("QuestHost","Apply",2UL,msg) == "QACK|7|1|", "completed hand-in is acknowledged again after rejoin");
        Set(msg,"ObjectiveId","other");
        Check(((string)Call("QuestHost","Apply",2UL,msg)).StartsWith("QACK|7|0|"), "unopened objective stays refused");
    }
    static void Craft()
    {
        Type guest = mod.GetType("CraftGuest");
        var known = (IDictionary)guest.GetField("known",All).GetValue(null);
        var buffered = (IDictionary)guest.GetField("buffered",All).GetValue(null);
        object msg = Blank(mod.GetType("CraftMsg"));
        Set(msg,"Kind","STATION"); Set(msg,"Key","oven"); Set(msg,"Scene","Market");
        Call("CraftGuest","Handle",2UL,msg);
        Check(known.Count == 1, "station accepted from area owner while lobby host is away");
        Call("CraftGuest","Reset");
        Call("CraftGuest","Handle",1UL,msg);
        Check(known.Count == 0, "old host cannot replace area owner's station");
        Call("CraftGuest","Reset");
        Set(msg,"Scene","Apartment");
        Call("CraftGuest","Handle",2UL,msg);
        Check(known.Count == 0, "other area's station ignored");
        Call("CraftGuest","State",2UL,"craft-state-123","{}");
        Check(buffered.Count == 1, "area owner's blob can arrive before its station header");
        Call("CraftGuest","State",1UL,"craft-state-456","{}");
        Check(!buffered.Contains("craft-state-456"), "former owner's blob ignored");
    }
    static void Layout()
    {
        foreach (var size in new[] {new[]{320,320},new[]{400,320},new[]{320,640},new[]{640,360},new[]{800,600},new[]{1280,720},
            new[]{1909,871},new[]{1920,1080},new[]{3440,1440},new[]{3840,1080},new[]{1024,768},new[]{480,320}})
        {
            int w = size[0], h = size[1];
            for (int count = 1; count <= 5; count++)
            {
                var boxes = (float[,])Call("LobbyLayout","Fit",(float)w,(float)h,count);
                bool ok = boxes.GetLength(0) == 8 + count;
                float scale=(float)Call("LobbyLayout","Scale",(float)w,(float)h);
                var scaled=(float[,])Call("LobbyLayout","Fit",w/scale,h/scale,count);
                ok &= Math.Abs((scaled[0,0]*2+scaled[0,2])*scale-w)<.01f &&
                      Math.Abs((scaled[0,1]*2+scaled[0,3])*scale-h)<.01f;
                if (w==1909) ok &= scaled[0,1]*scale>100 && scaled[0,2]*scale>=1000;
                for (int k=0;k<scaled.GetLength(0);k++)
                    ok &= scaled[k,0]>=0 && scaled[k,1]>=0 && (scaled[k,0]+scaled[k,2])*scale<=w+.01f &&
                          (scaled[k,1]+scaled[k,3])*scale<=h+.01f;
                for (int i = 0; i < boxes.GetLength(0); i++)
                {
                    float x=boxes[i,0], y=boxes[i,1], width=boxes[i,2], height=boxes[i,3];
                    ok &= width > 0 && height > 0 && x >= 0 && y >= 0 && x+width <= w+.01f && y+height <= h+.01f;
                    if (i == 0) continue;
                    ok &= x >= boxes[0,0] && y >= boxes[0,1] && x+width <= boxes[0,0]+boxes[0,2]+.01f &&
                          y+height <= boxes[0,1]+boxes[0,3]+.01f;
                    if (i >= 8) ok &= width >= 130 && height >= 25;
                    for (int j=1; j<i; j++)
                        ok &= x+width <= boxes[j,0]+.01f || y+height <= boxes[j,1]+.01f ||
                              boxes[j,0]+boxes[j,2] <= x+.01f || boxes[j,1]+boxes[j,3] <= y+.01f;
                }
                Check(ok,"lobby fits without overlap " + w + "x" + h + ", " + count + " buttons");
            }
        }
    }
    static void Clock()
    {
        Func<bool,bool,bool,float,bool> send = (load,world,ready,now) =>
            (bool)Call("WorldSync","HostReady",load,world,ready,now,12f);
        Check(!send(true,true,true,13f) && !send(false,false,true,13f) && !send(false,true,false,13f),"no loading, menu or disabled clock sent");
        Check(!send(false,true,true,11.99f) && send(false,true,true,12f),"resume after host clock settles");
        Check((bool)Call("WorldSync","KeepSample",17f,true),"long host load retains guest clock");
        Check(!(bool)Call("WorldSync","KeepSample",17f,false),"stale sample released outside host world");
        Check((float)Call("WorldSync","PredictionAge",17f)==5f && (float)Call("WorldSync","PredictionAge",1f)==1f,"guest prediction freezes during extended loads");
    }
    static int published;
    static void OnSeconds(int seconds) { published += seconds; }
    // Runs the installed game's own TimeOfDayAzure.CalculateDeltaTime, then the mod's prefix in front of it.
    static int GameStep(object time, object ctl, int prev, int cur, bool guarded)
    {
        Set(ctl, "m_timeOfDay", (cur + 0.5f) / 3600f); // GetTimeline() returns m_timeOfDay
        Set(time, "prevTime", prev);
        published = 0;
        bool run = true;
        if (guarded)
        {
            FieldInfo dt = time.GetType().GetField("deltaTime", All), inv = time.GetType().GetField("deltaTimeInvert", All);
            object[] args = { time, prev, dt.GetValue(time), inv.GetValue(time) };
            run = (bool)mod.GetType("WorldHooks").GetMethod("DeltaPrefix", All).Invoke(null, args);
            Set(time, "prevTime", (int)args[1]);
            Set(time, "deltaTime", (int)args[2]);
            Set(time, "deltaTimeInvert", (int)args[3]);
        }
        if (run)
        {
            try { time.GetType().GetMethod("CalculateDeltaTime", All).Invoke(time, null); }
            catch (TargetInvocationException e) { if (published == 0) Console.WriteLine("  step threw: " + e.GetBaseException().GetType().Name + " " + e.GetBaseException().Message + " " + e.GetBaseException().StackTrace); } // later minute/day bookkeeping needs Unity; SecondsPassed already ran
        }
        return published;
    }
    static void SmokeHooks()
    {
        Type stats = game.GetType("PlayerStats"), data = game.GetType("ItemData"), cons = game.GetType("OS.Items.ItemConsumable");
        Check(stats.GetMethod("UpdateValues", All, null, new[] { data, cons }, null) != null, "PlayerStats.UpdateValues(ItemData, ItemConsumable) exists for the smoking hook");
        FieldInfo type = cons.GetField("Type", All);
        Check(type != null && type.FieldType.IsEnum && Enum.IsDefined(type.FieldType, "Smoke"), "ItemConsumable.Type has a Smoke value");
        FieldInfo fp = game.GetType("ThirdPersonCameraCollision").GetField("firstperson", All);
        Check(fp != null && fp.FieldType == typeof(bool), "ThirdPersonCameraCollision.firstperson tells first from third person");
        Check(game.GetType("Item").GetProperty("Prefab", All) != null, "Item.Prefab gives the cigarette model");
        Type itemStack = game.GetType("ItemStack"), slotCtl = game.GetType("SlotController");
        Check(data.GetField("stack", All) != null && data.GetField("slotController", All) != null && slotCtl != null && slotCtl.GetField("itemStack", All) != null
            && itemStack.GetField("itemReference", All) != null && itemStack.GetField("itemId", All) != null, "the smoked item is found through ItemData.stack / slotController.itemStack and their item reference");
        Type handItem = game.GetType("PlayerHandItems+IPlayerHandItem");
        Check(handItem != null && handItem.GetProperty("fullyEquipped", All) != null && handItem.GetProperty("objectFirstPerson", All) != null && handItem.GetProperty("objectThirdPerson", All) != null,
            "hand items have fullyEquipped (a drawn flashlight) and first- and third-person models");        Type flash = game.GetType("WieldableItem.Flashlight");
        FieldInfo on = flash.GetField("on", All), slot = flash.GetField("slotType", All);
        Check(on != null && on.FieldType == typeof(bool) && slot != null && slot.FieldType.IsEnum && Enum.IsDefined(slot.FieldType, "Head"), "Flashlight.on and slotType (Head) exist for the light sync");
        Type storage = game.GetType("Storage"), multi = game.GetType("LightTurnOffOnMultiState"), candle = game.GetType("CandleLight"), set = game.GetType("LightsON"), listener = game.GetType("PowerGridListener");
        Check(storage.GetMethod("SetPowerSwitch", All, null, new[] { typeof(bool) }, null) != null && storage.GetProperty("PowerSwitchedOn", All) != null && storage.GetField("powerGridListener", All) != null, "Storage power switch members exist for the lamp sync");
        Check(multi.GetMethod("SetState", All, null, new[] { typeof(int) }, null) != null && multi.GetField("currentState", All) != null && multi.GetField("lightStates", All) != null, "multi-state lamp members exist");
        Check(candle.GetMethod("Ignite", All) != null && candle.GetMethod("Extinguish", All) != null && candle.GetField("burning", All) != null, "candle members exist");
        Check(set.GetMethod("TurnON", All) != null && set.GetMethod("TurnOFF", All) != null && set.GetField("isOn", All) != null, "light set members exist");
        Check(listener.GetMethod("OnPowerGridUpdated", All) != null && listener.GetMethod("OnGridPowerOn", All) != null && listener.GetMethod("OnGridPowerOff", All) != null, "power grid listener methods exist for the power hook");
        Type manu = game.GetType("manufacturing"), proc = game.GetType("manufacturingProcess"), timerT = game.GetType("TimeOfDayAzure+Timer");
        Check(manu.GetMethod("Craft", All, null, Type.EmptyTypes, null) != null && manu.GetMethod("StartSpeedUpTime", All) != null && manu.GetField("craftsInProgresses", All) != null && manu.GetField("RequirePlayer", All) != null, "manufacturing craft members exist for the craft pace");
        Check(proc.GetMethod("ProcessStarted", All, null, new[] { typeof(int) }, null) != null && proc.GetField("process", All) != null, "manufacturingProcess timer members exist");
        Check(timerT.GetField("remainingInSeconds", All) != null && timerT.GetField("timeInSeconds", All) != null && game.GetType("TimeOfDayAzure").GetField("dayLenghtInMinutes", All) != null, "craft timer fields exist");
        Type mh = game.GetType("PlayerStatsMentalHealth");
        Check(mh.GetField("currentStatus", All) != null && mh.GetField("mentalHealthTarget", All) != null && mh.GetField("mentalHealthChangeRate", All) != null && mh.GetField("effectiveMentalHealth", All) != null, "mental health fields exist for the effects log");
        Type saving = game.GetType("SavingUI");
        Check(saving.GetMethod("ShowSavingUI", All, null, new[] { typeof(bool) }, null) != null && saving.GetMethod("HideSavingUI", All, null, Type.EmptyTypes, null) != null
            && saving.GetField("savingUI", All) != null && saving.GetField("savingUIFullScreen", All) != null && saving.GetField("instance", All) != null, "the saving screen members exist for the speed guard");
        MethodInfo raise = mod.GetType("Smoking").GetMethod("Raise", All);
        Check((float)raise.Invoke(null, new object[] { 1.5f }) == 1f && (float)raise.Invoke(null, new object[] { 0f }) == 0f
            && (float)raise.Invoke(null, new object[] { 3f }) == 0f, "the cigarette is at the mouth mid-drag and down before the exhale");
    }
    static void Elapsed()
    {
        Type azure = game.GetType("TimeOfDayAzure");
        Check(azure.GetMethod("CalculateDeltaTime", All, null, Type.EmptyTypes, null) != null, "TimeOfDayAzure.CalculateDeltaTime() exists for the elapsed-time guard");
        FieldInfo prevField = azure.GetField("prevTime", All);
        Check(prevField != null && prevField.FieldType == typeof(int), "TimeOfDayAzure.prevTime is the int the guard injects");
        object time = Blank(azure);
        object ctl = Blank(azure.GetField("timeController", All).FieldType);
        Set(time, "timeController", ctl);
        Set(time, "currentTimeAndDay", Blank(game.GetType("TimeAndDay")));
        azure.GetField("instance", All).SetValue(null, time);
        FieldInfo seconds = azure.GetField("SecondsPassed", All);
        seconds.SetValue(null, Delegate.CreateDelegate(seconds.FieldType, typeof(GameChecks).GetMethod("OnSeconds", All)));

        // The bug, reproduced on the game's own code: one second back is published as a whole day.
        Check(GameStep(time, ctl, 36005, 36004, false) == 86399, "unguarded game publishes 86399 s for one second back");
        Check(GameStep(time, ctl, 8 * 3600, 20 * 3600, false) == 12 * 3600, "unguarded game publishes a 12 h re-seed jump");

        Type sync = mod.GetType("WorldSync");
        sync.GetField("ownClock", All).SetValue(null, Blank(game.GetType("TimeAndDay")));
        sync.GetField("sessionTime", All).SetValue(null, time);
        try
        {
            Check(GameStep(time, ctl, 36005, 36004, true) == 0 && (int)prevField.GetValue(time) == 36005, "guarded: one second back publishes nothing and holds prevTime");
            Check(GameStep(time, ctl, 36005, 36007, true) == 2, "guarded: after a hold only the new seconds count");
            Check(GameStep(time, ctl, 36000, 36001, true) == 1, "guarded: ordinary progression still counts");
            Check(GameStep(time, ctl, 86399, 2, true) == 3, "guarded: a real midnight counts 3 s");
            Check(GameStep(time, ctl, 36000, 36000 + 3 * 3600, true) == 3 * 3600, "guarded: accelerated time (sleep/wait) still counts");
            FieldInfo deltaField = azure.GetField("deltaTime", All);
            Check(deltaField != null && (int)deltaField.GetValue(time) == 3 * 3600, "TimeOfDayAzure.deltaTime carries the step to UpdateTimers");
            Check(GameStep(time, ctl, 36000 + 3 * 3600, 36000 + 3 * 3600 - 1, true) == 0 && (int)deltaField.GetValue(time) == 0, "guarded: a held step clears deltaTime so the game Timers do not repeat the last step");
            Check(GameStep(time, ctl, 40000, 30000, true) == 0 && (int)deltaField.GetValue(time) == 0, "guarded: a rebase clears deltaTime");
            Check(GameStep(time, ctl, 40000, 30000, true) == 0 && (int)prevField.GetValue(time) == 30000, "guarded: a large correction back rebases without publishing");
            sync.GetField("reseedFor", All).SetValue(null, time);
            Check(GameStep(time, ctl, 8 * 3600, 20 * 3600, true) == 0 && (int)prevField.GetValue(time) == 20 * 3600, "guarded: a re-seed jump publishes nothing");
            Check(GameStep(time, ctl, 20 * 3600, 20 * 3600 + 5, true) == 5, "guarded: counting resumes after a re-seed");
            sync.GetField("sessionTime", All).SetValue(null, null);
            Check(GameStep(time, ctl, 36005, 36004, true) == 86399, "guard is inactive when this guest is not following that clock (host, solo)");
        }
        finally
        {
            sync.GetField("ownClock", All).SetValue(null, null);
            sync.GetField("sessionTime", All).SetValue(null, null);
            sync.GetField("reseedFor", All).SetValue(null, null);
            seconds.SetValue(null, null);
            azure.GetField("instance", All).SetValue(null, null);
        }
    }
    static bool FromInteraction()
    {
        object[] args = { null };
        bool r = (bool)mod.GetType("SaunaHooks").GetMethod("FromInteraction", All).Invoke(null, args);
        return r;
    }
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    static bool Interact() { return FromInteraction(); }
    static void Guards()
    {
        Check(!FromInteraction(), "a sauna call from a timer or trigger is not taken for a player's press");
        Check(Interact(), "a sauna call under an Interact is taken for a player's press");
        Type dc = game.GetType("DialogueController");
        object controller = Blank(dc);
        FieldInfo closed = dc.GetField("onDialogueClosed", All);
        Check(closed != null && closed.GetValue(controller) == null, "DialogueController.onDialogueClosed exists and starts empty");
        // The fill-in comes before the log line; offline, logging needs the game's runtime and may throw.
        try { mod.GetType("GroupTalkHooks").GetMethod("ClosedPrefix", All).Invoke(null, new object[] { controller }); }
        catch (TargetInvocationException) { }
        Check(closed.GetValue(controller) != null, "a conversation closed without a close callback gets an empty one");
    }
    static void Has(string type, string member, Type kind)
    {
        Type t = game.GetType(type);
        FieldInfo f = t == null ? null : t.GetField(member, All);
        Check(f != null && (kind == null || f.FieldType == kind), type + "." + member + " is still there");
    }
    // Members the mod reaches by name for guests at keypads, panels, signs and item givers and for a watcher's camera.
    static void GuestUse()
    {
        Has("Keypad", "open", typeof(bool));
        Has("Keypad", "onSuccess", game.GetType("Relay"));
        Has("KeypadUI", "currentKeypad", game.GetType("Keypad"));
        Has("EditableSign", "editing", game.GetType("EditableSign"));
        Has("InteractableItemGiver", "currentAmount", typeof(int));
        Has("InteractableItemGiver", "onInteract", game.GetType("Relay"));
        Has("InteractableItemGiver", "onInteractFailed", game.GetType("Relay"));
        Has("ThirdPersonCameraController", "firstpersonSoftLock", typeof(bool));
        Has("ThirdPersonCameraController", "lookAtTarget", null);
        Type giver = game.GetType("InteractableItemGiver");
        Check(giver.GetMethod("UpdateState", All) != null && giver.GetMethod("RefillItemGiver", All) != null && giver.GetProperty("HasInfiniteAmount", All) != null, "item giver state methods are still there");
        Check(game.GetType("EditableSign").GetMethod("StopEditing", All, null, new[] { typeof(bool) }, null) != null, "EditableSign.StopEditing(bool) is still there");
        foreach (string name in new[] { "TriggerSuccess", "TriggerFailure" })
            Check(game.GetType("Keypad").GetMethod(name, All, null, Type.EmptyTypes, null) != null, "Keypad." + name + " is still there");
    }
    static void Tenement()
    {
        Check(Call("TenementParts", "Target") != null, "the building rebuild still takes the arguments it is guarded by");
        foreach (string[] screen in (string[][])mod.GetType("DeadPanels").GetField("Screens", All).GetValue(null))
        {
            Type panel = game.GetType(screen[0]);
            FieldInfo station = panel == null ? null : panel.GetField(screen[1], All);
            Check(station != null && game.GetType("GameController").BaseType.IsAssignableFrom(station.FieldType) && panel.GetMethod("ForceExit", All, null, Type.EmptyTypes, null) != null, screen[0] + " keeps its station in " + screen[1]);
        }
        foreach (string list in (string[])mod.GetType("DeadPanels").GetField("Holds", All).GetValue(null)) Has("GameController", list, null);
        Check(game.GetType("CollectibleItem").GetMethod("InvokeActions", All, null, Type.EmptyTypes, null) != null, "held use still goes through InvokeActions");
        Has("CollectibleItem", "amount", typeof(int));
        Type rest = game.GetType("WaitingController").GetNestedType("Type", All);
        Has("WaitingController", "waitingType", rest);
        Check((int)Enum.Parse(rest, "None") == 0 && (int)Enum.Parse(rest, "Arrest") == 9 && Enum.GetValues(rest).Length == 13, "the kinds of rest are numbered as the save rule expects");
        Has("ShowVersion", "Versiontext", null);
        Has("ThirdPersonCameraCollision", "distance", typeof(float));
        Has("ThirdPersonCameraCollision", "disableCollisionUpdate", typeof(bool));
        Has("PauseMenu", "saveDisabledList", null);
        // Seats in a loaded save.
        Has("InteractableChair", "playerSitting", typeof(bool));
        Has("InteractableChair", "playerSittingGlobal", typeof(bool));
        Has("InteractableLadder", "playerClimbing", typeof(bool));
        Has("InteractableLadder", "playerClimbingGlobal", typeof(bool));
        Has("ThirdPersonCameraController", "followPlayerDisabled", typeof(bool));
        Has("ThirdPersonCameraController", "clampChairEnabled", typeof(bool));
        foreach (string seat in new[] { "InteractableChair", "InteractableLadder", "ThirdPersonCameraController" })
            Check(game.GetType(seat).GetMethod("OnLoadingGame", All | BindingFlags.DeclaredOnly, null, Type.EmptyTypes, null) != null, seat + " loads itself from a save");
        // Walking NPCs: the animation takes a world velocity, and its own update can be held.
        Type walk = game.GetType("NPCController").GetField("movementAnimation", All).FieldType;
        Type velocity = null;
        foreach (MethodInfo m in walk.GetMethods(All)) if (m.Name == "Animate" && m.GetParameters().Length == 1) velocity = m.GetParameters()[0].ParameterType;
        Check(velocity != null && velocity.Name == "Vector3", "NPC walking takes a velocity");
        Check(walk.GetField("updateDisabled", All) != null, "NPC walking can be driven from outside");
        // A world saved during a talk or on a seat must not hold that player's locked view.
        Type view = game.GetType("ThirdPersonCameraController");
        Type locks = mod.GetType("SaveLocks");
        object eye = FormatterServices.GetUninitializedObject(view);
        string[] lockNames = (string[])locks.GetField("Names", All).GetValue(null);
        foreach (string name in lockNames)
        {
            Has("ThirdPersonCameraController", name, typeof(bool));
            view.GetField(name, All).SetValue(eye, true);
        }
        bool freed = (bool)locks.GetMethod("Free", All).Invoke(null, new[] { eye });
        foreach (string name in lockNames) freed &= !(bool)view.GetField(name, All).GetValue(eye);
        Check(freed && !(bool)locks.GetMethod("Free", All).Invoke(null, new[] { eye }), "every lock on the view is dropped, and only then reported");
        foreach (FieldInfo f in view.GetFields(All)) if (f.FieldType == typeof(bool) && (f.Name.EndsWith("Disabled") || f.Name.EndsWith("Lock"))) Check(Array.IndexOf(lockNames, f.Name) >= 0 || f.Name == "moveDisabled", "the view has no lock the mod does not know: " + f.Name);
        Type slots = Assembly.Load("ObenseuerCore").GetType("ObenseuerCore.SaveSlots");
        Check(slots.GetField("inFlightUntil", All) != null && slots.GetField("inFlightUntil", All).FieldType == typeof(float), "the framework's note of a running save is still there");
        Check(game.GetType("SaveController").GetMethod("Autosave", All) != null && game.GetType("EventCamera") != null, "the world can be saved without the Save button");
        Has("Crosshair", "crosshair", null);
        Has("InteractObjects", "disableInteracting", typeof(bool));
        Check(game.GetType("Sleep").GetMethod("Use", All, null, Type.EmptyTypes, null) != null && game.GetType("WaitingController").GetProperty("IsSleeping", All) != null, "a bed in use and a sleeping player can be told");
        Has("InteractableChair", "cameraPosition", null);
        Bells(game, mod);
        // A guest's renovation is found on the host through the tenement's own renovation groups.
        Type groupType = game.GetType("TenementUpgradeGroup");
        Has("TenementUpgradeGroup", "updateGroup", game.GetType("TenementUpgrade").MakeArrayType());
        Has("TenementApartment", "type", game.GetType("TenementApartmentType"));
        foreach (string owner in new[] { "TenementApartmentType", "TenementGeneral" })
        {
            int groups = 0;
            foreach (FieldInfo field in game.GetType(owner).GetFields(All)) if (field.FieldType == groupType) groups++;
            Check(groups >= 5, owner + " still lists its renovations in groups (" + groups + ")");
        }
        // The Mods window opens from the Esc menu instead of a Tab menu tab; the join screen measures its steps.
        Assembly core = Assembly.Load("ObenseuerCore");
        Type tab = core.GetType("ObenseuerCore.ModMenuTab"), window = core.GetType("ObenseuerCore.ModMenuWindow");
        Check(tab != null && tab.GetMethod("Build", All) != null, "the framework's Mods tab is still built by ModMenuTab.Build");
        Has("InteractObjects", "interactable", null);
        Check(Type.GetType("ObenseuerCore.NetBlob, ObenseuerCore") != null && Type.GetType("ObenseuerCore.NetBlob, ObenseuerCore").GetField("outgoing", All) != null, "NetBlob keeps its outgoing transfers in a field named outgoing");
        Check(window != null && window.GetMethod("Open", All, null, Type.EmptyTypes, null) != null, "the framework's Mods window still opens by Open()");
        Has("LoadingScreen", "operation", Assembly.Load("UnityEngine.CoreModule").GetType("UnityEngine.AsyncOperation"));
        Type blob = core.GetType("ObenseuerCore.NetBlob");
        Check(blob.GetMethod("Progress", new[] { typeof(ulong), typeof(int) }) != null, "an incoming transfer can be measured");
        // A player's pose carries where they look, down is positive.
        MethodInfo pose = mod.GetType("PoseSync").GetMethod("Parse", All);
        foreach (string line in new[] { "1.50|0|1|0.00|-35", "1.50|0|1|0.00|90", "1.50|0|1|0.00|91", "1.50|0|1|0.00|NaN", "1.50|0|1|0.00|-35|270", "1.50|0|1|0.00|1|361", "1.50|0|1|0.00|1|-2", "1.50|0|1|0.00|1|2|3" })
        {
            object[] args = { line, null };
            bool read = (bool)pose.Invoke(null, args);
            bool good = line.EndsWith("|-35") || line.EndsWith("|90") || line.EndsWith("|270");
            object pitch = read ? args[1].GetType().GetField("Pitch", All).GetValue(args[1]) : null;
            Check(read == good && (!good || (float)pitch == (line.EndsWith("|90") ? 90f : -35f)), "the view angle in a pose: " + line);
        }
        // A line's script sets its variables inside the Lua interpreter: the real one runs here.
        Assembly talks = Assembly.Load("Assembly-CSharp-firstpass");
        Type lua = talks.GetType("PixelCrushers.DialogueSystem.Lua"), dialogueLua = talks.GetType("PixelCrushers.DialogueSystem.DialogueLua");
        Check(talks.GetType("PixelCrushers.DialogueSystem.ConversationModel").GetMethod("ExecuteEntry", All) != null, "a conversation line still runs its script");
        MethodInfo raw = lua.GetMethod("RunRaw", All, null, new[] { typeof(string), typeof(bool), typeof(bool) }, null);
        Check(raw != null, "scripts still go through Lua.RunRaw");
        // Its first use empties the tables, so that comes before they are filled.
        System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(dialogueLua.TypeHandle);
        raw.Invoke(null, new object[] { "Variable = {}; Actor = {}; Actor[\"Hank_M\u00f6belmann\"] = {}", false, true });
        raw.Invoke(null, new object[] { "Variable[\"PassmoreKnowsPassword\"] = true;\nActor[\"Hank_M\u00f6belmann\"].Start = 2", false, true });
        MethodInfo valueOf = mod.GetType("DialogueProbe").GetMethod("ValueOf", All);
        object known = valueOf.Invoke(null, new[] { dialogueLua.GetMethod("GetVariable", new[] { typeof(string) }).Invoke(null, new object[] { "PassmoreKnowsPassword" }) });
        Check(known is bool && (bool)known, "a variable set by a line's script reads back as it is sent");
        object start = valueOf.Invoke(null, new[] { dialogueLua.GetMethod("GetTableField", new[] { typeof(string), typeof(string), typeof(string) }).Invoke(null, new object[] { "Actor", "Hank_M\u00f6belmann", "Start" }) });
        Check(start is float && (float)start == 2f, "and so does an NPC's field");
        // What a guest's talk sets goes out, is read by the host, and lands in the host's own dialogue state.
        raw.Invoke(null, new object[] { "Variable[\"PassmoreKnowsPassword\"] = false; Actor[\"Hank_M\u00f6belmann\"].Start = 0", false, true });
        Type talkWire = mod.GetType("TalkWire");
        foreach (object sent in new[] { talkWire.GetMethod("Var", All).Invoke(null, new object[] { "n-1", "PassmoreKnowsPassword", true }), talkWire.GetMethod("Field", All).Invoke(null, new object[] { "n-1", "Actor", "Hank_M\u00f6belmann", "Start", 2f }) })
        {
            object[] read = { sent, null };
            Check((bool)talkWire.GetMethod("TryParse", All).Invoke(null, read) && (bool)talkWire.GetMethod("IsWrite", All).Invoke(null, new[] { read[1] }), "the host takes it as a write: " + sent);
            object[] valid = { read[1], null };
            Check((bool)talkWire.GetMethod("Valid", All).Invoke(null, valid), "and accepts it (" + valid[1] + ")");
            talkWire.GetMethod("Apply", All).Invoke(null, new[] { read[1] });
        }
        known = valueOf.Invoke(null, new[] { dialogueLua.GetMethod("GetVariable", new[] { typeof(string) }).Invoke(null, new object[] { "PassmoreKnowsPassword" }) });
        start = valueOf.Invoke(null, new[] { dialogueLua.GetMethod("GetTableField", new[] { typeof(string), typeof(string), typeof(string) }).Invoke(null, new object[] { "Actor", "Hank_M\u00f6belmann", "Start" }) });
        Check(known is bool && (bool)known && start is float && (float)start == 2f, "the host knows Passmore's password and the NPC's step after a guest's talk");
        Check(game.GetType("TaskController").GetMethod("ObjectiveActive", new[] { typeof(string), typeof(string) }) != null, "a quest step can be looked up");
        // The shared mail pile, the shower's flags and the tool swing.
        Has("MailController", "receivedMail", null);
        Has("MailController", "parcelCard", null);
        foreach (string part in new[] { "onMailAmount", "onMailTaken", "onMailReceived", "mode" }) Has("Mailbox", part, null);
        Check((int)Enum.Parse(game.GetType("Mailbox").GetNestedType("Mode", All), "Receive") == 0, "the mailbox by the door is of the receiving kind");
        Check(game.GetType("RandommailSender").GetMethod("CurrentTime", All) != null && game.GetType("Mailbox").GetMethod("TakeMail", All) != null, "the daily mail and taking mail are still there");
        Has("InteractableShower", "showerOn", typeof(bool));
        Has("InteractableShower", "waterOn", typeof(bool));
        Check(game.GetType("InteractableShower").GetMethod("StopWater", All, null, Type.EmptyTypes, null) != null, "a shower can stop its water");
        Has("WieldableItem.MeleeWeapon", "holdStarted", typeof(bool));
        foreach (string step in new[] { "onPrimaryUse", "Use", "PrimaryStopHold" }) Check(game.GetType("WieldableItem.MeleeWeapon").GetMethod(step, All, null, Type.EmptyTypes, null) != null, "MeleeWeapon." + step + " is still there");
        foreach (string clip in new[] { "twerk_a", "twerk_b", "twerk_c", "sit", "guitar_hold", "guitar_play", "swing", "sleep", "sleep_arm" }) Check(mod.GetManifestResourceInfo(clip + ".emote") != null, "the animation " + clip + " is in the mod file");
        Check(game.GetType("WaitingController").GetMethod("Sleep", All, null, new[] { typeof(int) }, null).ReturnType == typeof(bool), "WaitingController.Sleep(seconds) is still there");
    }
    static int made;

    static object Make(Assembly game, string type)
    {
        object o = FormatterServices.GetUninitializedObject(game.GetType(type));
        FieldInfo id = Assembly.Load("UnityEngine.CoreModule").GetType("UnityEngine.Object").GetField("m_InstanceID", All);
        if (id != null && id.FieldType == typeof(int)) id.SetValue(o, ++made);
        return o;
    }

    // One output that calls a method on something after a while, the way the game's scenes store it.
    static Array Output(Assembly game, object target, string method, float delay)
    {
        Type output = game.GetType("Outputs.output");
        object evt = Activator.CreateInstance(game.GetType("Outputs.outputEvent"));
        object group = Assembly.Load("UnityEngine.CoreModule").GetType("UnityEngine.Events.UnityEventBase").GetField("m_PersistentCalls", All).GetValue(evt);
        FieldInfo list = group.GetType().GetField("m_Calls", All);
        Type callType = list.FieldType.GetGenericArguments()[0];
        object call = Activator.CreateInstance(callType, true);
        callType.GetField("m_Target", All).SetValue(call, target);
        callType.GetField("m_MethodName", All).SetValue(call, method);
        ((System.Collections.IList)list.GetValue(group)).Add(call);
        object o = FormatterServices.GetUninitializedObject(output);
        output.GetField("OnTrigger", All).SetValue(o, evt);
        output.GetField("delay", All).SetValue(o, delay);
        Array a = Array.CreateInstance(output, 1);
        a.SetValue(o, 0);
        return a;
    }

    // Whoever rings a bell gets the talk it starts; the floodgates are known to everyone.
    static void Bells(Assembly game, Assembly mod)
    {
        MethodInfo follow = mod.GetType("TalkErrand").GetMethod("Follow", All);
        Type relayType = game.GetType("Relay"), buttonType = game.GetType("Button");
        object bell = Make(game, "Button"), relay = Make(game, "Relay"), second = Make(game, "Relay"), talk = Make(game, "InteractableTalk");
        buttonType.GetField("OnPressed", All).SetValue(bell, Output(game, relay, "triggerOutputs", 0f));
        relayType.GetField("outputs", All).SetValue(relay, Output(game, talk, "Interact", 0f));
        System.Collections.IList found = (System.Collections.IList)follow.Invoke(null, new[] { bell });
        Check(found.Count == 1 && ReferenceEquals(found[0].GetType().GetField("Talk", All).GetValue(found[0]), talk), "Passmore's doorbell leads to his talk");
        buttonType.GetField("pressDelay", All).SetValue(bell, 0.5f);
        relayType.GetField("outputs", All).SetValue(relay, Output(game, second, "triggerOutputs", 2f));
        relayType.GetField("outputs", All).SetValue(second, Output(game, talk, "StartDialogue", 1f));
        found = (System.Collections.IList)follow.Invoke(null, new[] { bell });
        Check(found.Count == 1 && (float)found[0].GetType().GetField("Delay", All).GetValue(found[0]) == 3.5f, "a call bell that takes its time is followed to the end");
        relayType.GetField("outputs", All).SetValue(second, Output(game, relay, "triggerOutputs", 0f));
        Check(((System.Collections.IList)follow.Invoke(null, new[] { bell })).Count == 0, "a button without a talk starts none, and a ring of relays ends");
        object gate = Make(game, "FloodGateControl");
        Type gateType = game.GetType("FloodGateControl");
        MethodInfo state = mod.GetType("FloodGates").GetMethod("State", All);
        string[] names = { "open", "closed", "alert", "powerOff" };
        for (int i = 0; i < names.Length; i++)
        {
            Has("FloodGateControl", names[i], typeof(bool));
            gateType.GetField(names[i], All).SetValue(gate, true);
            Check((int)state.Invoke(null, new[] { gate }) == 1 << i, "a floodgate tells that it is: " + names[i]);
            gateType.GetField(names[i], All).SetValue(gate, false);
        }
        Has("FloodGateControl", "isBlinking", typeof(bool));
        Has("FloodGateControl", "randomBreak", typeof(bool));
        foreach (string step in new[] { "OpenFloodGate", "CloseFloodGate", "TurnOn", "TurnOff", "StartShowAlertLight", "StopCoroutines" }) Check(gateType.GetMethod(step, All, null, Type.EmptyTypes, null) != null, "FloodGateControl." + step + " is still there");
        Check(game.GetType("InteractableTalk").GetMethod("StartDialogue", new[] { typeof(string) }).GetParameters()[0].ParameterType == typeof(string), "a talk can be started by name");
    }

    static void Menus()
    {
        Check((string)Call("GroupTalkPrompt","Clean","Malone\nPetronis")=="Malone Petronis","invite names stay on one line");
        Check((string)Call("GroupTalkPrompt","Clean","  ")=="Someone","empty invite label has a fallback");
        Func<char,bool> icons = c => "O-()9/".IndexOf(c)>=0;
        Func<char,bool> upper = c => !char.IsLower(c);
        Func<char,bool> ascii = c => c>=32 && c<=126;
        Check(!(bool)Call("CoopMenu","CoversLabels",icons),"reject sparse icon glyphs from the pause menu");
        Check(!(bool)Call("CoopMenu","CoversLabels",upper),"reject uppercase-only menu fonts");
        Check((bool)Call("CoopMenu","CoversLabels",ascii),"accept full ASCII menu labels");
        string pending = (string)Call("BodyPick","HostKey","Saves/One/Slot1","");
        Check(!string.IsNullOrEmpty(pending) && pending != (string)Call("BodyPick","HostKey","Saves/Two/Slot1",""),"host appearance available before a guest joins and distinct per save");
        string key = (string)Call("BodyPick","HostKey","Saves/One/Slot1","abc123");
        var choices = new Dictionary<string,string> { {pending,"npc:Test"} };
        Call("BodyPick","Promote",choices,pending,key);
        Check(key=="host:abc123" && choices[key]=="npc:Test" && !choices.ContainsKey(pending),"early selection follows assigned world ID");
        choices[pending] = "own";
        Call("BodyPick","Promote",choices,pending,key);
        Check(choices[key]=="npc:Test","existing world appearance wins");
        foreach (var size in new[] {new[]{1909,871},new[]{1280,720},new[]{1024,768},new[]{3440,1440},new[]{720,1280},new[]{640,360}})
        {
            foreach(var card in new[] {new[]{900,600},new[]{850,610},new[]{260,108},new[]{500,174}})
            {
                float scale=(float)Call("CoopMenu","Scale",(float)size[0],(float)size[1],(float)card[0],(float)card[1]);
                Check(scale>0 && (card[0]+7)*scale<size[0] && (card[1]+7)*scale<size[1],"menu "+card[0]+" fits "+size[0]+"x"+size[1]);
            }
        }
    }
    static void Predicted()
    {
        Type interactable = game.GetType("Interactable");
        Type button = game.GetType("Button");
        Type lantern = game.GetType("Lantern");
        Check(button != null && button.IsSubclassOf(interactable), "Button is still an Interactable");
        Check(lantern != null && lantern.IsSubclassOf(interactable), "Lantern is still an Interactable");
        FieldInfo on = button == null ? null : button.GetField("pressdelayOn", All);
        FieldInfo delay = button == null ? null : button.GetField("pressDelay", All);
        Check(on != null && on.FieldType == typeof(bool) && delay != null && delay.FieldType == typeof(float), "Button.pressdelayOn and Button.pressDelay are still a bool and a float");
        foreach (string name in new string[] { "OnPressed", "OnUnpressed", "useOld", "OnPressedCmd", "OnUnpressedCmd", "CmdTargetObject" })
            Check(button != null && button.GetField(name, All) != null, "Button." + name + " is still there for the press prediction check");
        foreach (string name in new string[] { "onCandleInserted", "onCandleBurntOut" })
            Check(lantern != null && lantern.GetField(name, All) != null, "Lantern." + name + " is still there for the press prediction check");
        Type output = game.GetType("Outputs.output");
        Type custom = game.GetType("Outputs.outputCustomEvent");
        Check(output != null && custom != null && custom.GetField("onTrigger", All) != null && custom.GetField("onTrigger", All).FieldType == typeof(string), "Outputs.outputCustomEvent still names its call in a string onTrigger");
        object plain = Blank(output);
        Array none = Array.CreateInstance(output, 1); none.SetValue(plain, 0);
        Check(Call("InteractableSync", "PredictBlocker", none) == null, "a button output with no calls is predicted");
        object call = Blank(custom); Set(call, "onTrigger", "Open");
        object withCall = Blank(output); Set(withCall, "outputCustomEvent", call);
        Array some = Array.CreateInstance(output, 1); some.SetValue(withCall, 0);
        Check(Call("InteractableSync", "PredictBlocker", some) != null, "a button output with a custom event call waits for the host");
    }
    // True when the method's IL calls a method of this name (call or callvirt).
    static bool Calls(MethodInfo method, string name)
    {
        if (method == null || method.GetMethodBody() == null) return false;
        byte[] il = method.GetMethodBody().GetILAsByteArray();
        for (int i = 0; i + 4 < il.Length; i++)
        {
            if (il[i] != 0x28 && il[i] != 0x6F) continue;
            int token = BitConverter.ToInt32(il, i + 1);
            try
            {
                MethodBase called = method.Module.ResolveMethod(token);
                if (called != null && called.Name == name) return true;
            }
            catch (Exception) { }
        }
        return false;
    }
    static void Records()
    {
        Type save = game.GetType("SaveController");
        Type header = save == null ? null : save.GetNestedType("ObjectDataHeader", All);
        Type file = save == null ? null : save.GetNestedType("SaveDataHeader", All);
        FieldInfo level = save == null ? null : save.GetField("tempSavedata_Level", All);
        FieldInfo global = save == null ? null : save.GetField("tempSavedata_Global", All);
        Type list = header == null ? null : typeof(List<>).MakeGenericType(header);
        Check(level != null && global != null && level.IsStatic && global.IsStatic && level.FieldType == list && global.FieldType == list, "SaveController keeps tempSavedata_Level and tempSavedata_Global as List<ObjectDataHeader>");
        Check(header != null && header.GetField("GUID", All) != null && header.GetField("GUID", All).FieldType == typeof(string) && header.GetField("Data", All) != null, "ObjectDataHeader still has GUID and Data");
        Check(file != null && file.GetField("Data", All) != null, "SaveDataHeader still keeps its records in Data");
        MethodInfo serialize = save == null ? null : save.GetMethod("Serialize", All, null, new[] { typeof(Type), typeof(object) }, null);
        Check(serialize != null && serialize.ReturnType == typeof(string), "SaveController.Serialize(Type, object) still exists");
        Check(save != null && save.GetEvent("SavingStarted", All) != null && save.GetEvent("SavingDone", All) != null, "SaveController.SavingStarted and SavingDone are still events");
        Check(save != null && save.GetField("LastSaveFolderPath", All) != null, "SaveController.LastSaveFolderPath is still there for the census save comparison");
        string[][] steps = {
            new[] { "DestructibleList", "OnSavingGameDestructibleList" },
            new[] { "FurniturePlaceable", "OnSavingGameLatePrimary" },
            new[] { "TenementUpgradeCleanupArea", "OnSavingGameLatePrimary" },
            new[] { "FurnitureManager", "OnSavingGameTertiary" },
            new[] { "GrowingSpot", "OnSavingGameTertiary" },
            new[] { "Button", "OnSavingGame" },
        };
        foreach (string[] s in steps)
        {
            Type type = game.GetType(s[0]);
            MethodInfo step = type == null ? null : type.GetMethod(s[1], All, null, Type.EmptyTypes, null);
            Check(step != null && step.DeclaringType == type && Calls(step, "SerializeData"), s[0] + " still saves in " + s[1]);
            object named = type == null ? null : Call("RecordCapture", "StepOf", type);
            Check((named as string) == s[1], "RecordCapture.StepOf(" + s[0] + ") is " + s[1]);
        }
    }
    static void Death()
    {
        Type money = game.GetType("Money");
        Type inventory = game.GetType("Inventory");
        Type slot = game.GetType("SlotController");
        Type item = game.GetType("Item");
        Check(money != null && money.GetMethod("RemoveMoney", All, null, new[] { typeof(float), typeof(bool) }, null) != null && money.GetMember("OCMoneyAmount", All).Length > 0 && money.GetMember("RMoneyAmount", All).Length > 0, "Money.RemoveMoney(float, bool) and the OC and RM amounts are still there for the death penalty");
        MethodInfo all = inventory == null ? null : inventory.GetMethod("AllSlots", All, null, new[] { typeof(bool), typeof(bool) }, null);
        Check(all != null && all.GetParameters()[0].Name == "ignoreBackpack" && all.GetParameters()[1].Name == "ignoreCharacterSlots", "Inventory.AllSlots(ignoreBackpack, ignoreCharacterSlots) is still there for the death penalty");
        Check(slot != null && slot.GetMethod("TakeItem", All, null, new[] { typeof(int) }, null) != null, "SlotController.TakeItem(int) is still there for the death penalty");
        Check(item != null && item.GetField("Categories", All) != null && item.GetField("Categories", All).FieldType == typeof(string[]) && item.GetField("Title", All) != null, "Item.Categories and Item.Title are still there for the death penalty");
        Check((string)Call("DeathPenaltyRule", "Format", 20.0, 2) == "DP|20|2", "the death penalty settings line reads DP|20|2");
    }
    static int Main(string[] args)
    {
        mod = Assembly.LoadFrom(args[0]);
        game = Assembly.Load("Assembly-CSharp");
        Check(!Array.Exists(mod.GetReferencedAssemblies(), r => r.Name == "ObenseuerCore.WebUi"), "no WebUI dependency");
        foreach (Action test in new Action[] { Dialogue, Quest, Craft, Layout, Menus, Clock, Elapsed, SmokeHooks, Guards, GuestUse, Tenement, Predicted, Records, Death })
        {
            try { test(); }
            catch(Exception e) { failed++; Console.WriteLine("ERROR " + e.GetBaseException()); }
        }
        return failed == 0 ? 0 : 1;
    }
}
