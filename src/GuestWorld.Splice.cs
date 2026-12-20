using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using ObenseuerCore;
using UnityEngine;

internal static partial class GuestWorld
{
    private static bool Place(WorldShip.WorldTicket ticket, out string error)
    {
        error = null;
        string world = GuestSession.Folder;
        string slot = Path.Combine(world, GuestSession.AutosaveSlot);
        string slot2 = Path.Combine(world, GuestSession.AutosaveSlot2);
        string full;
        if (!PathOk(world, out full) || !PathOk(slot, out full) || !PathOk(slot2, out full))
        {
            error = "the coop folder is not under the coop root";
            return false;
        }
        if (!Wipe(slot) || !Wipe(slot2))
        {
            error = "could not clear " + slot;
            return false;
        }
        byte[] profile;
        bool fromMirror;
        ProfileMirror.Choose(ticket, out profile, out fromMirror);
        if (!GuestProfile.Receipts.Restore(profile))
        {
            error = "the profile transaction receipts are invalid";
            return false;
        }
        if (!fromMirror && profile != null) GuestProfile.Receipts.ConfirmRestored(GuestProfile.Sha256(profile));
        byte[] globals;
        int hostCount;
        int removedCount;
        int profileCount;
        if (!GuestSplice.Splice(ticket.Files[WorldShip.GlobalsFile], GuestSplice.RemoveSetFor(profile), profile, out globals, out error, out hostCount, out removedCount, out profileCount)) return false;
        if (GuestSplice.LastRepair != null) CoopLog.Log.Info("coop: world objects shared with the host's player entries were given their own copy (" + GuestSplice.LastRepair + "), for example a quest item the host carries");
        int expected = hostCount - removedCount + profileCount;
        if (profile == null)
        {
            CoopLog.Log.Info("coop: the ticket carries no profile, the guest starts a fresh character");
            GuestBackstory.MarkFresh();
        }
        else GuestBackstory.Clear();
        if (profile != null && fromMirror) CoopLog.Log.Info("coop: the guest's mirror of " + profile.Length + " bytes (" + profileCount + " entries) is newer than the ticket copy, so it is spliced and sent back");
        else if (profile != null) CoopLog.Log.Info("coop: the ticket carries a " + profile.Length + " byte profile of " + profileCount + " entries");
        try
        {
            Directory.CreateDirectory(slot);
        }
        catch (Exception e)
        {
            error = "could not create " + slot + ": " + e.Message;
            return false;
        }
        string written = Path.Combine(slot, WorldShip.GlobalsFile);
        if (!Write(written, globals, out error)) return false;
        string hash = Hash(globals);
        string sceneFile = GuestSession.Scene + WorldShip.SceneSuffix;
        byte[] levelFile;
        if (ticket.Files.TryGetValue(sceneFile, out levelFile) && !Write(Path.Combine(slot, sceneFile), levelFile, out error)) return false;
        if (!Write(Path.Combine(slot, WorldShip.DialogueFile), ticket.Files[WorldShip.DialogueFile], out error)) return false;
        byte[] optional;
        if (ticket.Files.TryGetValue(WorldShip.InfoFile, out optional) && !Write(Path.Combine(slot, WorldShip.InfoFile), optional, out error)) return false;
        if (ticket.Files.TryGetValue(WorldShip.WorldIdFile, out optional))
        {
            string idPath = Path.Combine(world, WorldShip.WorldIdFile);
            if (PathOk(idPath, out full) && !Write(idPath, optional, out error)) return false;
            if (!Write(Path.Combine(slot, WorldShip.CoopFolder, WorldShip.WorldIdFile), optional, out error)) return false;
        }
        byte[] readBack = Read(written);
        if (readBack == null || Hash(readBack) != hash)
        {
            error = "the spliced Globals file did not hold its bytes on disk";
            return false;
        }
        CoopLog.Log.Info("coop: placed " + GuestSplice.EntryCount(globals) + " entries into " + slot + " (sha256 " + hash.Substring(0, 16) + ")");
        if (!VerifySpliced(globals, expected, out error)) return false;
        if (fromMirror) GuestProfile.Stage(profile, "the mirror is newer than the ticket");
        return true;
    }

    private static bool VerifySpliced(byte[] globals, int expected, out string error)
    {
        error = null;
        if (GameDeserialize == null)
        {
            error = "the game has no SaveController.Deserialize(string, Type, string, out Exception)";
            return false;
        }
        Type header = HeaderType;
        if (header == null)
        {
            error = "the game has no SaveController.SaveDataHeader type";
            return false;
        }
        string text = Encoding.UTF8.GetString(Strip(globals));
        object[] args = new object[] { WorldShip.GlobalsFile, header, text, null };
        object parsed = null;
        try
        {
            parsed = GameDeserialize.Invoke(null, args);
        }
        catch (Exception e)
        {
            error = "the game parser threw on the spliced Globals file: " + e.Message;
            return false;
        }
        Exception exception = args[3] as Exception;
        if (parsed == null || exception != null)
        {
            error = "the game parser refused the spliced Globals file" + (exception != null ? ": " + exception.Message : "");
            return false;
        }
        FieldInfo dataField = header.GetField("Data", BindingFlags.Public | BindingFlags.Instance);
        IList list = dataField != null ? dataField.GetValue(parsed) as IList : null;
        if (list == null)
        {
            error = "the game header has no Data list";
            return false;
        }
        if (list.Count != expected)
        {
            error = "the game parser read " + list.Count + " entries of " + expected;
            return false;
        }
        if (GuestSplice.EntryCount(globals) != expected)
        {
            error = "the spliced Globals file reads " + GuestSplice.EntryCount(globals) + " entries of " + expected;
            return false;
        }
        return true;
    }

    private static void Spawn()
    {
        Transform body = GameRefs.LocalPlayer;
        PlayerLocator locator = PlayerLocator.instance;
        if (body == null || locator == null) return;
        if (hostX == 0f && hostY == 0f && hostZ == 0f)
        {
            CoopLog.Log.Info("coop: the host sent no position, the guest stays at the scene entrypoint");
            ArmFallGuard(body.position, body.eulerAngles.y);
            return;
        }
        Vector3 saved;
        float savedYaw;
        if (!spawnIsFollow && GuestSpot.TryGet(GuestSession.WorldId, GameRefs.AreaId, out saved, out savedYaw))
        {
            Vector3 floor;
            if (Ground(saved, saved.y, out floor) && TeleportTo(floor, savedYaw))
            {
                CoopLog.Log.Info("coop: guest spawned at its last spot in this world " + floor.ToString());
                ArmFallGuard(floor, savedYaw);
                return;
            }
            CoopLog.Log.Info("coop: the guest's last spot " + saved.ToString() + " has no floor now, spawning beside the host");
        }
        Vector3 host = new Vector3(hostX, hostY, hostZ);
        string how;
        Vector3 target = SpawnPoint(host, hostYaw, out how);
        if (TeleportTo(target, hostYaw))
        {
            CoopLog.Log.Info("coop: guest spawned at " + target.ToString() + " " + how);
            ArmFallGuard(target, hostYaw);
        }
    }

    // A spot beside the host that is on the same side of every wall and has a floor under it. The old spawn put the
    // guest 1.5 m to the host's right whatever was there, and its ground probe also took trigger volumes for floors,
    // so a guest could land behind a wall or on nothing and fall out of the map (12-12, General Store).
    private static Vector3 SpawnPoint(Vector3 host, float yaw, out string how)
    {
        Quaternion turn = Quaternion.Euler(0f, yaw, 0f);
        Vector3[] sides = { Vector3.right, Vector3.left, Vector3.back, Vector3.forward };
        string[] names = { "right of", "left of", "behind", "in front of" };
        for (int i = 0; i < sides.Length; i++)
        {
            Vector3 candidate = host + turn * sides[i] * SpawnOffset;
            Vector3 ground;
            if (Linecast(host + Vector3.up * SpawnEye, candidate + Vector3.up * SpawnEye)) continue;
            if (!Ground(candidate, host.y, out ground)) continue;
            how = names[i] + " the host";
            return ground;
        }
        Vector3 under;
        if (Ground(host, host.y, out under))
        {
            how = "on the host's spot (no free side)";
            return under;
        }
        how = "on the host's spot (no floor found, the host's own height is used)";
        return host + Vector3.up * 0.1f;
    }

    private static bool Linecast(Vector3 from, Vector3 to)
    {
        return Physics.Linecast(from, to, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
    }

    private static bool Ground(Vector3 at, float hostHeight, out Vector3 point)
    {
        point = at;
        RaycastHit hit;
        if (!Physics.Raycast(at + Vector3.up * GroundProbeUp, Vector3.down, out hit, GroundProbeUp + GroundProbeDown, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) return false;
        float rise = hit.point.y - hostHeight;
        if (rise > SpawnMaxRise || rise < -SpawnMaxDrop) return false;
        point = hit.point + Vector3.up * 0.1f;
        return true;
    }

    private static bool TeleportTo(Vector3 position, float yaw)
    {
        Transform body = GameRefs.LocalPlayer;
        PlayerLocator locator = PlayerLocator.instance;
        if (body == null || locator == null) return false;
        GameObject marker = new GameObject("CoopGuestSpawn");
        try
        {
            marker.transform.position = position;
            marker.transform.eulerAngles = new Vector3(0f, yaw, 0f);
            marker.transform.localScale = body.localScale;
            locator.Teleport(marker.transform);
            return true;
        }
        catch (Exception e)
        {
            CoopLog.Once("GuestWorld.spawn", e);
            return false;
        }
        finally
        {
            UnityEngine.Object.Destroy(marker);
        }
    }

    // For a short while after a guest load, a guest that drops far below where it was placed is put back there.
    private static void ArmFallGuard(Vector3 safe, float yaw)
    {
        fallSafe = safe;
        fallYaw = yaw;
        fallUntil = Time.realtimeSinceStartup + FallGuardSeconds;
        fallRescues = 0;
    }

    private static void FallGuardTick()
    {
        if (fallUntil <= 0f) return;
        if (Time.realtimeSinceStartup > fallUntil || GuestSession.Current != GuestSession.Phase.Loaded)
        {
            fallUntil = 0f;
            return;
        }
        Transform body = GameRefs.LocalPlayer;
        if (body == null) return;
        float drop = fallSafe.y - body.position.y;
        if (!FallGuardRule.Rescue(drop, fallRescues)) return;
        fallRescues++;
        CoopLog.Log.Info("coop: the guest fell " + drop.ToString("0.0", CultureInfo.InvariantCulture) + " m below where it was placed, put back at " + fallSafe.ToString() + " (rescue " + fallRescues + ")");
        if (TeleportTo(fallSafe, fallYaw)) Session.SetNotice("You fell through the floor after loading and were put back.");
        fallUntil = Time.realtimeSinceStartup + FallGuardSeconds;
    }

    public static bool LoadRoutineActive
    {
        get { return loadRoutineActive; }
    }
}
