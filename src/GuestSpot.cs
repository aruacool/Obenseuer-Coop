using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

// A guest comes back where it left a host's world (same area), instead of beside the host. The spot is kept on the
// guest's own machine for each host world, refreshed every few seconds while the guest is in that world.
internal static class GuestSpot
{
    private const string FileName = "last-spots.txt";
    private const float SaveEvery = 5f;
    private static Dictionary<string, SpotBook.Spot> book;
    private static float nextSave;
    private static string sentText;

    private static string PathOf()
    {
        return Path.Combine(GuestWorld.CoopRoot(), FileName);
    }

    private static void Load()
    {
        if (book != null) return;
        try
        {
            string path = PathOf();
            book = SpotBook.Parse(File.Exists(path) ? File.ReadAllText(path) : "");
        }
        catch (Exception e)
        {
            CoopLog.Once("GuestSpot.Load", e);
            book = new Dictionary<string, SpotBook.Spot>(StringComparer.Ordinal);
        }
    }

    public static bool TryGet(string worldId, string scene, out Vector3 position, out float yaw)
    {
        position = Vector3.zero;
        yaw = 0f;
        Load();
        SpotBook.Spot s;
        if (string.IsNullOrEmpty(worldId) || !book.TryGetValue(worldId, out s) || s.Scene != scene) return false;
        position = new Vector3(s.X, s.Y, s.Z);
        yaw = s.Yaw;
        return true;
    }

    public static void Tick()
    {
        try
        {
            float now = Time.unscaledTime;
            if (now < nextSave) return;
            nextSave = now + SaveEvery;
            if (!Session.IsGuest || GuestSession.Current != GuestSession.Phase.Loaded || GuestWorld.SpawnPending) return;
            Transform body = GameRefs.LocalPlayer;
            string world = GuestSession.WorldId;
            string scene = GameRefs.AreaId;
            if (body == null || !SpotBook.Ok(world) || !SpotBook.Ok(scene) || SaveController.Loading) return;
            Load();
            Vector3 p = body.position;
            book[world] = new SpotBook.Spot { Scene = scene, X = p.x, Y = p.y, Z = p.z, Yaw = body.eulerAngles.y };
            string text = SpotBook.Write(book);
            if (text == sentText) return;
            File.WriteAllText(PathOf(), text);
            sentText = text;
        }
        catch (Exception e)
        {
            CoopLog.Once("GuestSpot.Tick", e);
        }
    }
}
