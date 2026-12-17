// Throwaway capture director for the Schemheim showcase. Never shipped in the mod.
// Starts a throwaway local world with a throwaway character, places a blueprint with the real
// Schemheim planner, lets Schemheim's Automatic mode build it, and writes one JPEG per frame
// at a fixed capture frame rate (game time advances 1/30 s per rendered frame, however slow).
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using BepInEx;
using HarmonyLib;
using SchemheimCapture;
using UnityEngine;

[BepInPlugin("fenari.SchemheimDirector", "SchemheimDirector", "0.0.1")]
[BepInDependency("fenari.Schemheim")]
public class Director : BaseUnityPlugin
{
    const string Character = "schemcam";
    static readonly string WorldName = Environment.GetEnvironmentVariable("DIRECTOR_WORLD") ?? "SchemheimShowcase";
    const string Seed = "SchemCam1";
    static Director I;
    string outDir, statusFile;
    int frame;
    bool recording;
    float t0 = -1; // director clock start (game time)
    string phase = "menu";
    object planner;
    Type plannerType;
    Vector3 site, camCenter;
    float camRadius = 20, camHeight = 8, camAngle;
    bool camOverride;
    Vector3 camPos; Quaternion camRot;
    float phaseStart;
    int totalPieces;

    void Awake()
    {
        I = this;
        outDir = Environment.GetEnvironmentVariable("DIRECTOR_OUT") ?? "/tmp/director";
        Directory.CreateDirectory(outDir);
        Directory.CreateDirectory(Path.Combine(outDir, "frames"));
        statusFile = Path.Combine(outDir, "status.log");
        new Harmony("fenari.SchemheimDirector").PatchAll(typeof(Director));
        Log("director awake");
    }

    void Log(string s)
    {
        Logger.LogInfo(s);
        File.AppendAllText(statusFile, $"{DateTime.Now:HH:mm:ss} t={Now:F1} f={frame} {phase}: {s}\n");
    }

    float Now => t0 < 0 ? 0 : Time.time - t0;

    [HarmonyPostfix, HarmonyPatch(typeof(GameCamera), "LateUpdate")]
    static void CamPost(GameCamera __instance)
    {
        if (I == null || !I.camOverride) return;
        __instance.transform.position = I.camPos;
        __instance.transform.rotation = I.camRot;
    }

    float menuSeen = -1;
    void Update()
    {
        try { Step(); }
        catch (Exception e) { Log("ERROR " + e); phase = "error"; Quit(); }
    }

    void Step()
    {
        if (phase == "menu")
        {
            var fejd = FejdStartup.instance;
            if (fejd == null || fejd.m_profiles == null) return;
            if (menuSeen < 0) { menuSeen = Time.realtimeSinceStartup; Log("main menu seen"); }
            if (Time.realtimeSinceStartup - menuSeen < 4) return;
            StartWorld(fejd);
            phase = "loading";
            return;
        }
        if (phase == "loading")
        {
            var p = Player.m_localPlayer;
            if (p == null || ZNetScene.instance == null || p.IsTeleporting()) return;
            if (phaseStart == 0) { phaseStart = Time.realtimeSinceStartup; Log("player spawned at " + p.transform.position); }
            if (Time.realtimeSinceStartup - phaseStart < 8) return;
            Setup(p);
            phase = "shots";
            Time.captureFramerate = 30;
            t0 = Time.time;
            recording = true;
            StartCoroutine(Capture());
            return;
        }
        if (phase == "shots") Shots();
        KeepClean();
    }

    void StartWorld(FejdStartup fejd)
    {
        var profile = new PlayerProfile(Character, (FileHelpers.FileSource)2);
        if (!PlayerProfile.HaveProfile(Character))
        {
            var pl = fejd.m_playerInstance.GetComponent<Player>();
            pl.GiveDefaultItems();
            profile.SetName("Schemcam");
            profile.m_firstSpawn = false;
            profile.SavePlayerData(pl);
            profile.Save();
            Log("created character");
        }
        fejd.m_profiles = SaveSystem.GetAllPlayerProfiles();
        fejd.SelectCharacter(Character, (FileHelpers.FileSource)2);
        fejd.UpdateWorldList(false);
        World world = World.HaveWorld(WorldName) ? fejd.FindWorld(WorldName) : null;
        if (world == null)
        {
            world = new World(WorldName, Seed);
            world.m_fileSource = (FileHelpers.FileSource)2;
            world.m_needsDB = false;
            SaveSystem.SetSaveNumber(0u);
            world.SaveWorldFWLData(DateTime.Now);
            SaveSystem.InvalidateCache(SaveDataType.World);
            Log("created world");
        }
        fejd.m_world = world;
        Game.m_serverOptionsSummary = "";
        ZNet.m_onlineBackend = OnlineBackendType.Steamworks;
        fejd.m_startingWorld = true;
        ZNet.SetServer(true, false, false, world.m_name, "", world);
        ZNet.ResetServerHost();
        fejd.TransitionToMainScene();
        Log("starting world");
    }

    void Setup(Player p)
    {
        p.SetGodMode(true);
        p.m_maxPlaceDistance = 30; // disclosed in the video: reach extended so one camera shot can watch the whole build
        QualitySettings.masterTextureLimit = 0;
        p.m_maxCarryWeight = 100000;
        EnvMan.instance.m_debugTimeOfDay = true;
        EnvMan.instance.m_debugTime = float.TryParse(Environment.GetEnvironmentVariable("DIRECTOR_TOD"), out var tod) ? tod : 0.42f;
        EnvMan.instance.m_debugEnv = "Clear";
        var inv = p.GetInventory();
        p.UnequipAllItems();
        inv.RemoveAll();
        var hammerPrefab = ObjectDB.instance.GetItemPrefab("Hammer");
        inv.AddItem(hammerPrefab, 1);
        var hammerName = hammerPrefab.GetComponent<ItemDrop>().m_itemData.m_shared.m_name;
        var hammer = inv.GetAllItems().FirstOrDefault(x => x.m_shared.m_name == hammerName);
        if (hammer == null) { Log("hammer not added; inventory: " + string.Join(",", inv.GetAllItems().Select(x => x.m_shared.m_name))); }
        foreach (var (name, stacks) in new[] { ("Wood", 16), ("RoundLog", 3), ("Stone", 2), ("Coal", 1), ("FineWood", 2), ("Resin", 1), ("Flint", 1) })
        {
            var prefab = ObjectDB.instance.GetItemPrefab(name);
            if (prefab == null) { Log("no item " + name); continue; }
            for (int i = 0; i < stacks; i++) inv.AddItem(prefab, prefab.GetComponent<ItemDrop>().m_itemData.m_shared.m_maxStackSize);
        }
        Log("inventory slots used " + inv.GetAllItems().Count);
        foreach (var go in hammer.m_shared.m_buildPieces.m_pieces)
        {
            var piece = go.GetComponent<Piece>();
            if (piece) p.AddKnownPiece(piece);
        }
        p.EquipItem(hammer);

        site = FindSite(p.transform.position);
        Log("site " + site);
        // Stand south of the site for the opening shots; the stations go up once the blueprint is
        // loaded and its footprint known (PlaceStations).
        var stand = site + new Vector3(0, 0, -11);
        stand.y = ZoneSystem.instance.GetGroundHeight(stand);
        Place(p, site + Vector3.up * 0.5f);
        camCenter = site + Vector3.up * 2;

        var info = BepInEx.Bootstrap.Chainloader.PluginInfos["fenari.Schemheim"];
        planner = info.Instance.GetType().GetField("planner", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(info.Instance);
        plannerType = planner.GetType();
        pendingStand = stand;
    }

    Vector3 pendingStand;
    readonly WalkPlan walk = new WalkPlan();
    Footprint footprint;
    Vector3 framePos; Quaternion frameRot = Quaternion.identity;
    Vector3 ToWorld(Vector3 local) => framePos + frameRot * local;

    // Reads the loaded blueprint's footprint in its own frame, moves the hologram so the footprint
    // is centred on the site, and puts a workbench by each side and a stonecutter by the south one.
    void FrameBlueprint()
    {
        var proj = Prop(planner, "Projection");
        var pieces = ((System.Collections.IEnumerable)Prop(proj, "Pieces")).Cast<object>().ToList();
        var matrix = proj.GetType().GetMethod("PieceMatrix");
        var pos = (Vector3)Prop(proj, "Position");
        var rot = (Quaternion)Prop(proj, "Rotation");
        var inv = Quaternion.Inverse(rot);
        footprint = Footprint.Of(pieces.Select(pc => inv * (((Matrix4x4)matrix.Invoke(proj, new[] { pc })).MultiplyPoint3x4(Vector3.zero) - pos)));
        var shift = site - (pos + rot * footprint.Centre); shift.y = 0;
        proj.GetType().GetProperty("Position").SetValue(proj, pos + shift);
        framePos = pos + shift; frameRot = rot;
        Log($"footprint x {footprint.MinX:F1}..{footprint.MaxX:F1} z {footprint.MinZ:F1}..{footprint.MaxZ:F1}, moved {shift}");
        foreach (var (kind, local) in CaptureLayout.Stations(footprint))
        {
            var at = ToWorld(local); at.y = ZoneSystem.instance.GetGroundHeight(at);
            var prefab = ZNetScene.instance.GetPrefab(kind == Station.Workbench ? "piece_workbench" : "piece_stonecutter");
            var face = ToWorld(footprint.Centre) - at; face.y = 0;
            Instantiate(prefab, at, Quaternion.LookRotation(face));
            Log($"{kind} at {at}");
        }
        pendingStand = ToWorld(CaptureLayout.Stand(footprint));
        pendingStand.y = ZoneSystem.instance.GetGroundHeight(pendingStand);
    }

    // Stand on whatever is underfoot: a built floor indoors, else the terrain.
    static Vector3 Grounded(Vector3 at)
    {
        float ground = ZoneSystem.instance.GetGroundHeight(at);
        var from = new Vector3(at.x, ground + 1.8f, at.z);
        if (Physics.Raycast(from, Vector3.down, out var hit, 3f, Player.m_localPlayer.m_placeRayMask, QueryTriggerInteraction.Ignore))
            ground = Mathf.Max(ground, hit.point.y);
        at.y = ground;
        return at;
    }

    Vector3 FindSite(Vector3 spawn)
    {
        float water = ZoneSystem.instance.m_waterLevel;
        Vector3 best = spawn; float bestScore = float.MaxValue;
        for (int r = 30; r <= 150; r += 10)
            for (int a = 0; a < 360; a += 15)
            {
                // The site's centre: the blueprint is moved onto it once loaded (FrameBlueprint).
                var c = spawn + Quaternion.Euler(0, a, 0) * Vector3.forward * r;
                float min = float.MaxValue, max = float.MinValue;
                for (float x = -12; x <= 12; x += 2)
                    for (float z = -12; z <= 12; z += 2)
                    {
                        float h = ZoneSystem.instance.GetGroundHeight(c + new Vector3(x, 0, z));
                        min = Mathf.Min(min, h); max = Mathf.Max(max, h);
                    }
                if (min < water + 1.5f) continue;
                float score = max - min + r * 0.004f;
                if (score < bestScore) { bestScore = score; best = c; best.y = min; }
            }
        Log($"site spread {bestScore:F2}");
        best.y = ZoneSystem.instance.GetGroundHeight(best);
        return best;
    }

    void ClearAround(Vector3 c, float radius)
    {
        int n = 0;
        foreach (var nview in FindObjectsOfType<ZNetView>())
        {
            if (!nview || !nview.IsValid()) continue;
            var go = nview.gameObject;
            if (go.GetComponent<Player>()) continue;
            var pos = go.transform.position;
            if (new Vector2(pos.x - c.x, pos.z - c.z).magnitude > radius) continue;
            if (go.GetComponent<Piece>() && go.GetComponent<Piece>().IsPlacedByPlayer()) continue;
            nview.ClaimOwnership();
            ZNetScene.instance.Destroy(go);
            n++;
        }
        Log($"cleared {n} objects");
    }

    float lastClean;
    void KeepClean()
    {
        if (Player.m_localPlayer == null || Time.time - lastClean < 1) return;
        lastClean = Time.time;
        var p = Player.m_localPlayer;
        p.AddStamina(1000);
        foreach (var it in p.GetInventory().GetAllItems()) if (it.m_shared.m_useDurability) it.m_durability = it.GetMaxDurability(); // capture setup: tools never wear out
        TopUp(p.GetInventory());
        foreach (var c in global::Character.GetAllCharacters().ToList())
            if (c && !c.IsPlayer() && Vector3.Distance(c.transform.position, site) < 80) { c.m_nview.ClaimOwnership(); ZNetScene.instance.Destroy(c.gameObject); }
    }

    // Capture setup: keep at least two stacks of every building material, so no blueprint runs out.
    static readonly string[] Materials = { "Wood", "RoundLog", "Stone", "Coal", "FineWood", "Resin", "Flint" };
    void TopUp(Inventory inv)
    {
        foreach (var name in Materials)
        {
            var prefab = ObjectDB.instance.GetItemPrefab(name);
            if (prefab == null) continue;
            var shared = prefab.GetComponent<ItemDrop>().m_itemData.m_shared;
            if (inv.CountItems(shared.m_name) < shared.m_maxStackSize * 2) inv.AddItem(prefab, shared.m_maxStackSize);
        }
    }

    object Call(string name, params object[] args)
    {
        var m = plannerType.GetMethods().First(x => x.Name == name && x.GetParameters().Length == args.Length);
        return m.Invoke(planner, args);
    }
    object Prop(object o, string name) => o.GetType().GetProperty(name).GetValue(o);

    int shot = 0;
    float shotStart;
    void NextShot() { shot++; shotStart = Now; Log("shot " + shot); }
    float ST => Now - shotStart;

    static void Place(Player p, Vector3 pos)
    {
        p.transform.position = pos;
        if (p.m_body) { p.m_body.position = pos; p.m_body.linearVelocity = Vector3.zero; }
    }

    void Shots()
    {
        var p = Player.m_localPlayer;
        if (shot >= 2)
        {
            var at = pendingStand;
            if (shot >= 4)
            {
                // Walk outside, and inside the walls when outside stalls (WalkPlan), so every piece
                // has a surface the hammer can see from the eye (facing does not matter to it).
                at = Grounded(ToWorld(walk.At(footprint, Now)));
            }
            Place(p, at + Vector3.up * 0.1f);
            var face = Vector3.ProjectOnPlane(site - at, Vector3.up);
            if (face.sqrMagnitude > 1e-4f) p.transform.rotation = Quaternion.LookRotation(face);
        }
        switch (shot)
        {
            case 0: // planner window open over the world: the Blueprints tab.
                Place(p, pendingStand + Vector3.up * 0.2f);
                p.transform.rotation = Quaternion.LookRotation(site - pendingStand);
                if (Now < 5) break;
                ClearAround(site, 30);
                Call("Refresh");
                Call("SetVisible", true, false);
                NextShot();
                break;
            case 1:
                if (ST < 5) break;
                // Load the blueprint at the site, with the planner's own Load + Fit to ground.
                var files = (string[])Prop(planner, "Files");
                Log("files: " + string.Join(", ", files));
                var file = files.First(f => f.EndsWith((Environment.GetEnvironmentVariable("DIRECTOR_BLUEPRINT") ?? "Longhouse") + ".blueprint"));
                Place(p, site + Vector3.up * 0.2f); // Load drops the hologram at the feet
                bool ok = (bool)Call("Load", file);
                Log("load " + ok + ": " + Prop(planner, "Status"));
                FrameBlueprint();
                Call("FitToGround");
                Log("fit: " + Prop(planner, "Status"));
                Place(p, pendingStand + Vector3.up * 0.2f);
                p.transform.rotation = Quaternion.LookRotation(site - pendingStand);
                NextShot();
                break;
            case 2:
                if (ST < 3) break;
                Call("SetVisible", false, false);
                var proj = Prop(planner, "Projection");
                totalPieces = ((System.Collections.ICollection)Prop(proj, "Pieces")).Count;
                Log("pieces " + totalPieces);
                camOverride = true; camAngle = -90;
                NextShot();
                break;
            case 3: // orbit the hologram
                Orbit(4f);
                if (ST < 6) break;
                var modeType = plannerType.Assembly.GetType("PlanBuild.Client.BuildMode");
                Call("SetMode", Enum.Parse(modeType, "Automatic"));
                Log("mode automatic"); walk.Start(Now);
                NextShot();
                break;
            case 4: // autobuild, camera orbits slowly
                Orbit(3f);
                var pr = Prop(planner, "Projection");
                int built = (int)pr.GetType().GetMethod("Count").Invoke(pr, new object[] { Enum.Parse(plannerType.Assembly.GetType("PlanBuild.Client.PieceState"), "Built") });
                bool wasInside = walk.Inside;
                walk.Update(Now, built);
                if (walk.Inside != wasInside) Log($"walk {(walk.Inside ? "inside" : "outside")} at {built}/{totalPieces}");
                if (Mathf.FloorToInt(ST) % 5 == 0 && Mathf.FloorToInt(ST) != lastLogged) { lastLogged = Mathf.FloorToInt(ST); Log($"built {built}/{totalPieces} status: {Prop(planner, "BuildStatus")}"); Diag(p, pr); }
                if (built >= totalPieces || walk.Finished || ST > float.Parse(Environment.GetEnvironmentVariable("DIRECTOR_BUILD_MAX") ?? "200"))
                { Log($"build end {built}/{totalPieces}"); NextShot(); }
                break;
            case 5:
                Orbit(6f);
                if (ST < 8) break;
                phase = "done"; recording = false;
                Log("done");
                Quit();
                break;
        }
        if (camOverride)
        {
            var dir = Quaternion.Euler(0, camAngle, 0) * Vector3.forward;
            camPos = camCenter - dir * camRadius + Vector3.up * camHeight;
            camRot = Quaternion.LookRotation(camCenter - camPos);
        }
    }
    int lastLogged = -1;
    void Diag(Player p, object pr)
    {
        var bf = BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Public;
        var asst = plannerType.GetField("assistance", bf).GetValue(planner);
        var at = asst.GetType();
        var aproj = at.GetField("projection", bf).GetValue(asst);
        var pos = (Vector3)Prop(pr, "Position"); var rad = (float)Prop(pr, "Radius");
        Log($"diag right={p.GetRightItem()?.m_dropPrefab?.name ?? "null"} rightName={p.GetRightItem()?.m_shared.m_name} take={p.TakeInput()} dist={Vector3.Distance(p.transform.position, pos):F1} rad={rad:F1} reach={p.m_maxPlaceDistance} aproj={(aproj != null)} mode={at.GetField("mode", bf).GetValue(asst)} ready={at.GetProperty("Ready", bf)?.GetValue(asst)} hasWork={Prop(pr, "HasWork")} pieceSel={Hud.IsPieceSelectionVisible()} visible={Prop(planner, "Visible")} enabled={Prop(planner, "PlacementEnabled")} pause={Prop(planner, "AssistancePauseReason")} ppos={p.transform.position}");
    }

    void Orbit(float degPerSec) => camAngle += degPerSec / 30f;

    // About a minute of frames (roughly 400 MB of JPGs at 1280x720) before the director gives up.
    const int MaxBacklog = 1800;

    IEnumerator Capture()
    {
        var wait = new WaitForEndOfFrame();
        Texture2D tex = null;
        while (recording)
        {
            yield return wait;
            int w = Screen.width, h = Screen.height;
            if (tex == null || tex.width != w || tex.height != h) tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply(false);
            File.WriteAllBytes(Path.Combine(outDir, "frames", $"f{frame:D6}.jpg"), tex.EncodeToJPG(88));
            frame++;
            // vantis-capture deletes frames as it encodes them; a backlog means it fell behind or died.
            if (frame % 30 == 0 && Directory.EnumerateFiles(Path.Combine(outDir, "frames")).Count() > MaxBacklog)
            { Log($"over {MaxBacklog} frames waiting to be encoded: the encoder is gone or stuck; quitting"); Quit(); }
        }
    }

    void Quit()
    {
        recording = false;
        Time.captureFramerate = 0;
        Log("quitting");
        Invoke(nameof(DoQuit), 2f);
    }
    void DoQuit() => Application.Quit();
}
