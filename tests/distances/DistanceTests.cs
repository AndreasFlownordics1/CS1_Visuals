using System;
using System.Collections.Generic;
using ColossalFramework;
using CS1Visuals;
using UnityEngine;

/// <summary>Runs Distances, GlassLod and Additive on a small made-up collection of assets, frame by frame and in the order the controller uses.</summary>
internal static class DistanceTests
{
    private static int _failed, _passed, _frame;
    private static Distances _distances;
    private static readonly CS1Visuals.Settings Choices = CS1Visuals.Settings.Defaults();
    private static readonly Dictionary<P, float> Shares = new Dictionary<P, float>();
    private static bool _original, _screenshot;
    private static int _lower, _treeStep;

    private static void Check(bool ok, string name)
    {
        if (ok) _passed++; else { _failed++; Console.WriteLine("FAILED: " + name); }
    }

    private static T Add<T>(T info) where T : PrefabInfo { PrefabCollection<T>.Loaded.Add(info); return info; }

    /// <summary>LOD models with a shader that does not know their places are never drawn, and all is put back.</summary>
    private static void LostModels(Shader rotors)
    {
        Material wrong = new Material { shader = rotors }, glow = new Material { shader = new Shader { name = "Custom/Particles/Additive (Soft)" } };
        int first = PrefabInfo.All.Count;
        BuildingInfo tower = new BuildingInfo { m_lodMaterialCombined = wrong }, house = new BuildingInfo(), mixed = new BuildingInfo { m_lodMaterialCombined = new PropInfo().m_lodMaterialCombined };
        BuildingInfoSub pane = new BuildingInfoSub { m_lodMaterialCombined = wrong }, sign = new BuildingInfoSub { m_lodMaterialCombined = glow, m_mesh = new Mesh { name = "AdditiveShader AlwaysOn 0.2 0.8" } };
        PropInfo window = new PropInfo { m_lodMaterialCombined = wrong }, bench = new PropInfo(), bare = new PropInfo { m_lodMaterialCombined = null };
        VehicleInfo helicopter = new VehicleInfo();
        helicopter.m_material.shader = rotors;
        Mesh one = tower.m_lodMeshCombined1, eight = pane.m_lodMeshCombined8, sixteen = window.m_lodMeshCombined16;

        GlassLod.Begin();
        Check(GlassLod.HiddenCount == 5, "five LOD models do not know their places: " + GlassLod.HiddenCount);
        Check(Drawn(tower) == 0 && Drawn(pane) == 0 && Drawn(sign) == 0 && Drawn(mixed) == 0 && Drawn(window) == 0, "none of them is drawn, one by one or many at a time");
        Check(Drawn(house) == 3 && Drawn(bench) == 4 && Drawn(bare) == 4, "all others are");
        Check(GlassLod.Holds(tower) && GlassLod.Holds(window) && !GlassLod.Holds(house) && tower.m_maxLodDistance >= 1000f && pane.m_maxLodDistance >= 1000f, "their full models stay, though only the LOD has the wrong shader");
        Mesh anew = tower.m_lodMeshCombined4 = new Mesh();
        GlassLod.Hold();
        Check(Drawn(tower) == 0, "a model the game makes anew is taken away too");
        GlassLod.End();
        Check(tower.m_lodMeshCombined1 == one && tower.m_lodMeshCombined4 == anew && pane.m_lodMeshCombined8 == eight && window.m_lodMeshCombined16 == sixteen && Drawn(tower) == 3 && Drawn(sign) == 3 && Drawn(window) == 4, "at the end the game has its own models");
        PrefabInfo.All.RemoveRange(first, PrefabInfo.All.Count - first);
    }

    /// <summary>Effects that are missing are taken out, and nothing else changes.</summary>
    private static void MissingEffects()
    {
        EffectInfo lamp = new EffectInfo { Seen = 1f }, smoke = new EffectInfo { Seen = 2f };
        PropInfo none = new PropInfo { name = "none", m_hasEffects = true, m_effects = Effects(null, null) };
        PropInfo some = new PropInfo { m_hasEffects = true, m_effects = Effects(lamp, null, smoke) };
        PropInfo off = new PropInfo { m_effects = Effects(lamp, null) };
        PropInfo whole = new PropInfo { m_hasEffects = true, m_effects = Effects(lamp) }, plain = new PropInfo();
        PropInfo.Effect[] before = whole.m_effects;
        PropInfo[] props = { none, null, some, off, whole, plain };
        int first = PrefabCollection<PropInfo>.Loaded.Count;
        PrefabCollection<PropInfo>.Loaded.AddRange(props);

        Check(LostEffects.Clear() == 3, "three props have an effect missing");
        Check(!none.m_hasEffects && none.m_effects.Length == 0, "a prop without any effect left has none to draw");
        Check(some.m_hasEffects && some.m_effects.Length == 2 && some.m_effects[0].m_effect == lamp && some.m_effects[1].m_effect == smoke, "a prop keeps the effects it has, in their order");
        Check(!off.m_hasEffects && off.m_effects.Length == 1, "effects that were off stay off");
        Check(whole.m_hasEffects && whole.m_effects == before && plain.m_effects == null, "all other props are left alone");
        Check(LostEffects.Clear() == 0, "and a second time there is nothing left to do");
        PrefabCollection<PropInfo>.Loaded.RemoveRange(first, props.Length);
        PrefabInfo.All.RemoveAll(delegate(PrefabInfo p) { return p is PropInfo && Array.IndexOf(props, (PropInfo)p) >= 0; });
    }

    /// <summary>The city's own clock, slower and back again.</summary>
    private static void Speeds()
    {
        SimulationManager city = SimulationManager.instance;
        CityPace pace = new CityPace();
        const float game = 1f / 60f;
        Live(pace, 1f);
        Check(Time.fixedDeltaTime == game && city.m_simulationTimeSpeed == 1f, "a player who chose nothing keeps the game's clock");
        for (int i = 0; i < 100; i++) Live(pace, 0.2f);
        Check(Same(Time.fixedDeltaTime, 1f / 12f) && Same(city.m_simulationTimeSpeed, 0.2f), "at 0.2 the city takes 12 steps in a second, also after many frames, and people walk as slowly");
        Live(pace, 0.5f);
        Check(Same(Time.fixedDeltaTime, 1f / 30f), "another speed goes from the game's clock, not from the last speed");
        city.FinalSimulationSpeed = 0;
        Live(pace, 0.2f);
        Check(Same(Time.fixedDeltaTime, game), "while the city is paused the tools get every beat");
        city.FinalSimulationSpeed = 3;
        Live(pace, 0.2f);
        Check(Same(Time.fixedDeltaTime, 1f / 12f), "and it is slow again afterwards");
        Time.fixedDeltaTime = 1f / 50f;
        Live(pace, 0.2f);
        Check(Same(Time.fixedDeltaTime, 0.1f), "a clock that another mod has set is the one to go by");
        pace.Restore();
        Check(Same(Time.fixedDeltaTime, 1f / 50f), "and the one to leave behind");
        Time.fixedDeltaTime = game;
        pace.Restore();
        Check(Time.fixedDeltaTime == game, "putting back twice changes nothing");
        city.FinalSimulationSpeed = 1;
    }

    private static void Live(CityPace pace, float share)
    {
        SimulationManager.instance.m_simulationTimeDelta = SimulationManager.instance.m_simulationTimeSpeed = 1f;
        pace.EveryFrame(share);
    }

    private static bool Same(float a, float b) { return Math.Abs(a - b) < 1e-4f; }

    private static PropInfo.Effect[] Effects(params EffectInfo[] all) { return Array.ConvertAll(all, delegate(EffectInfo e) { return new PropInfo.Effect { m_effect = e }; }); }

    private static int Drawn(BuildingInfoBase b) { return (b.m_lodMeshCombined1 == null ? 0 : 1) + (b.m_lodMeshCombined4 == null ? 0 : 1) + (b.m_lodMeshCombined8 == null ? 0 : 1); }
    private static int Drawn(PropInfo p) { return (p.m_lodMeshCombined1 == null ? 0 : 1) + (p.m_lodMeshCombined4 == null ? 0 : 1) + (p.m_lodMeshCombined8 == null ? 0 : 1) + (p.m_lodMeshCombined16 == null ? 0 : 1); }

    private static int Main()
    {
        // The first building is made of glass and the first thing is a light. Both keep distances of their own.
        Shader rotors = new Shader { name = "Custom/Vehicles/Vehicle/Rotors" };
        PropInfo light = Add(new PropInfo { m_mesh = new Mesh { name = "AdditiveShader AlwaysOn 0.2 0.8" } });
        PropInfo thing = Add(new PropInfo()), lamp = Add(new PropInfo { m_effects = new PropInfo.Effect[] { new PropInfo.Effect { m_effect = new EffectInfo { Seen = 900f } } } });
        PropInfo plain = Add(new PropInfo { m_lodMesh = null, Size = 3f }), glassThing = Add(new PropInfo());
        glassThing.m_material.shader = rotors;
        PropInfo decal = Add(new PropInfo { m_isDecal = true });
        decal.m_material.shader = new Shader { name = "Custom/Props/Decal/Blend" };
        BuildingInfo glass = Add(new BuildingInfo());
        glass.m_material.shader = rotors;
        BuildingInfoSub part = new BuildingInfoSub();
        BuildingInfo house = Add(new BuildingInfo { m_props = new BuildingInfo.Prop[] { new BuildingInfo.Prop { m_finalProp = thing } }, m_subMeshes = new BuildingInfo.MeshInfo[] { new BuildingInfo.MeshInfo { m_subInfo = part }, new BuildingInfo.MeshInfo { m_subInfo = part } } });
        NetInfo road = Add(new NetInfo { Beside = thing });
        TreeInfo tree = Add(new TreeInfo());
        VehicleInfoSub trailer = new VehicleInfoSub();
        VehicleInfo car = Add(new VehicleInfo { m_subMeshes = new VehicleInfo.MeshInfo[] { new VehicleInfo.MeshInfo { m_subInfo = trailer } } });
        CitizenInfo person = Add(new CitizenInfo());
        // As many as in a city full of assets.
        for (int i = 0; i < 9000; i++) if (i % 3 == 0) Add(new BuildingInfo()); else Add(new PropInfo());
        RenderManager.LevelOfDetail = 2;
        GlassLod.Use(Choices);
        LostModels(rotors);
        MissingEffects();
        Speeds();
        house.m_maxPropDistance = thing.m_maxRenderDistance;
        RenderManager.instance.UpdateGroups(10);
        RenderManager.instance.UpdateGroups(20);

        Additive.Begin();
        GlassLod.Use(Choices);
        GlassLod.Begin();
        Check(Additive.Count == 1 && GlassLod.Count == 2, "the light and both glass models are found");
        Check(GlassLod.Holds(glass) && GlassLod.Holds(glassThing) && !GlassLod.Holds(house) && !GlassLod.Holds(tree) && Additive.Holds(light) && !Additive.Holds(thing), "and nothing else");
        _distances = new Distances();
        double game = Sum();
        string squares = Squares();
        Check(squares == "425/900", "the squares begin as the game has them: " + squares);

        int before = PrefabInfo.Refreshed;
        Set(true);
        Frames(100);
        Check(PrefabInfo.Refreshed == before && Sum() == game && Squares() == squares, "a player who chose nothing pays nothing");

        // The Distance page.
        Shares[P.FarTrees] = 2f;
        Set(false);
        Check(tree.m_lodRenderDistance == 300f, "a slider has to rest first");
        Pass(0.1f);
        Shares[P.FarTrees] = 3f;
        Set(false);
        Pass(0.2f);
        Check(tree.m_lodRenderDistance == 300f, "and waits for as long as it moves");
        Pass(0.1f);
        Check(tree.m_lodRenderDistance == 900f && Squares() == "900/900" && thing.m_maxRenderDistance == 200f, "then trees stand in full three times as far away, and nothing else changes");
        Steady("while trees are farther away");
        Shares[P.FarProps] = 2f; Shares[P.FarBuildings] = 2f; Shares[P.FarRoads] = 0.5f; Shares[P.FarVehicles] = 2f; Shares[P.FarPeople] = 0.5f;
        Set(true);
        Check(thing.m_maxRenderDistance == 400f && thing.m_lodRenderDistance == 100f && plain.m_maxRenderDistance == 1000f && plain.m_lodRenderDistance == 1000f && lamp.m_maxRenderDistance == 1000f, "things follow their slider, up to 1000 m");
        Check(house.m_maxLodDistance == 900f && house.m_minLodDistance == 700f && part.m_maxLodDistance == 900f && house.m_maxPropDistance == 400f, "a house follows its own, with the things around it, and a part that is there twice is stretched once");
        Check(road.m_segments[0].m_lodRenderDistance == 200f && road.m_nodes[0].m_lodRenderDistance == 200f && road.m_maxPropDistance == 400f, "a road follows its own, with the things beside it");
        Check(car.m_maxRenderDistance == 1400f && trailer.m_maxRenderDistance == 1400f && person.m_maxRenderDistance == 200f && person.m_lodRenderDistance == 75f, "and so do vehicles and people");
        Check(Squares() == "900/1000" && glass.m_maxLodDistance >= 1000f && glass.m_minLodDistance == glass.m_maxLodDistance && light.m_maxRenderDistance >= 2700f, "glass stays in full, and lights are seen from far away");
        // One that goes through everything in each frame would cost more than all else together.
        Steady("with glass and a light first in the lists");
        Shares.Clear();
        Shares[P.FarProps] = 0.5f;
        Set(true);
        Check(thing.m_maxRenderDistance == 100f && lamp.m_maxRenderDistance == 900f && house.m_maxPropDistance == 100f, "nearer by, a lamp that shines stays");
        Shares.Clear();
        Set(true);
        Check(Sum() == game && Squares() == squares, "at 100 % everything is the game's own again: " + Squares());

        // Screenshot mode.
        double chosen = game;
        foreach (string with in new string[] { "", " with own distances" })
        {
            if (with.Length > 0) { Shares[P.FarTrees] = 1.5f; Shares[P.FarProps] = 1.5f; Set(true); chosen = Sum(); squares = Squares(); }
            _screenshot = true;
            Set(false);
            Check(tree.m_lodRenderDistance == 100000f && thing.m_lodRenderDistance == 100000f && house.m_minLodDistance == 100000f && part.m_minLodDistance == 100000f && car.m_lodRenderDistance == 100000f && person.m_lodRenderDistance == 100000f
                && road.m_segments[0].m_lodRenderDistance == 100000f && road.m_maxPropDistance == 100000f && house.m_maxPropDistance == 100000f && Squares() == "100000/1000", "screenshot mode draws all in full at once" + with + ": " + Squares());
            Steady("in screenshot mode" + with);
            _screenshot = false;
            Set(false);
            Check(Sum() == chosen && Squares() == squares, "and everything is back afterwards" + with + ": " + Squares());
        }
        Shares.Clear();
        Set(true);
        squares = Squares();

        // The options page. The controller always passes the same object, and changes what is in it.
        Choices.LodTrees = 2000f;
        Set(false);
        Check(tree.m_lodRenderDistance == 300f, "a slider among the options has to rest too");
        Pass(0.3f);
        Check(tree.m_lodRenderDistance == 2000f && Squares() == "2000/900", "then it works in an open city, as far away as it says: " + Squares());
        Choices.LodTrees = 100f; Choices.LodBuildings = 50f; Choices.LodProps = 80f; Choices.LodRoads = 25f; Choices.LodVehicles = 40f; Choices.LodPeople = 5000f;
        Set(false);
        Pass(0.3f);
        Check(tree.m_lodRenderDistance == 100f && house.m_minLodDistance == 225f && house.m_maxLodDistance == 450f && thing.m_lodRenderDistance == 160f && road.m_segments[0].m_lodRenderDistance == 100f && car.m_lodRenderDistance == 280f && person.m_lodRenderDistance == 400f, "and each of them again");
        Steady("with distances from the options");
        chosen = Sum();
        _original = true;
        Set(true);
        Check(Sum() == game, "the game's own while the player compares");
        _original = false;
        Set(true);
        Check(Sum() == chosen, "and the chosen ones when the button is let go");
        Choices.ResetLod();
        Choices.MinProps = 3000f; Choices.MinBuildings = 800f; Choices.MinRoads = 700f; Choices.MinVehicles = 1500f;
        Set(true);
        Check(thing.m_maxRenderDistance == 3000f && house.m_minLodDistance == 800f && house.m_maxPropDistance == 3000f && road.m_segments[0].m_lodRenderDistance == 700f && car.m_maxRenderDistance == 1500f && Squares() == "425/3000", "the least distances count for all: " + Squares());
        Choices.ResetLod();
        Choices.DecalFade = 2000f;
        Set(true);
        Check(decal.m_maxRenderDistance == 2200f && thing.m_maxRenderDistance == 200f && Squares() == "425/2200", "decals fade where the player says: " + Squares());
        Choices.ResetLod();
        Set(true);
        Check(Sum() == game && Squares() == squares, "putting those distances back leaves nothing: " + Squares());

        // "Keep it smooth", and the option in the game itself.
        _lower = 1; _treeStep = 1;
        Set(true);
        Check(RenderManager.LevelOfDetail == 1 && Close(house.m_maxLodDistance, 318.2f) && Close(tree.m_lodRenderDistance, 195f), "a step lowers the level of detail, and trees by steps of their own");
        Steady("while it is lowered");
        _lower = _treeStep = 0;
        Set(true);
        Check(RenderManager.LevelOfDetail == 2 && Sum() == game && Squares() == squares, "and gives it back");
        Shares[P.FarBuildings] = 2f;
        Set(true);
        SavedInt.Chosen = 1;
        RenderManager.LevelOfDetail = 1;
        Check(Close(house.m_maxLodDistance, 318.2f), "when the player changes the game's option, the game sets its own");
        Frames(1);
        Check(Close(house.m_maxLodDistance, 636.4f), "and ours follow in the next frame");
        Steady("afterwards");
        foreach (BuildingInfo b in PrefabCollection<BuildingInfo>.Loaded) b.RefreshLevelOfDetail();
        Frames(1);
        Check(Close(house.m_maxLodDistance, 636.4f), "also when another mod makes the game work them out again");
        SavedInt.Chosen = 2;
        RenderManager.LevelOfDetail = 2;
        Frames(1);

        // What is left behind in the memory. A whole set of choices for every asset was too much.
        Set(true);
        GC.Collect();
        long memory = GC.GetTotalMemory(false);
        Shares[P.FarBuildings] = 1.5f; Shares[P.FarProps] = 1.2f;
        Set(true);
        memory = GC.GetTotalMemory(false) - memory;
        Check(memory < 100000, "a change leaves " + memory + " bytes behind for " + PrefabInfo.All.Count + " assets");
        GC.Collect();
        memory = GC.GetTotalMemory(false);
        Shares.Clear();
        Set(true);
        memory = GC.GetTotalMemory(false) - memory;
        Check(memory < 100000 && Sum() == game, "and going back to 100 % leaves " + memory);

        // Every way of leaving with something chosen.
        for (int way = 0; way < 4; way++)
        {
            if (way == 1) _screenshot = true;
            if (way == 2) Choices.LodTrees = 700f;
            if (way == 3) { _lower = 1; _treeStep = 2; }
            Set(true);
            _distances.Restore();
            GlassLod.Hold();
            Additive.Hold();
            Check(Sum() == game && Squares() == squares && RenderManager.LevelOfDetail == 2, "at the end the game has its own distances, way " + way + ": " + Squares());
            _screenshot = false;
            Choices.ResetLod();
            _lower = _treeStep = 0;
            Set(true);
        }
        Console.WriteLine("Distances: " + _passed + " passed, " + _failed + " failed");
        return _failed == 0 ? 0 : 1;
    }

    /// <summary>What the controller does when something has been chosen.</summary>
    private static void Set(bool atOnce)
    {
        _distances.Set(new GameState.Values { Shares = _original ? new Dictionary<P, float>() : Shares }, Choices, _original, _lower, _treeStep, atOnce, _screenshot);
        GlassLod.Use(Choices);
        GlassLod.Hold();
        Additive.Hold();
    }

    /// <summary>What it does in every frame.</summary>
    private static void Frames(int count)
    {
        for (; count > 0; count--)
        {
            bool hold = _frame++ % 32 == 0;
            hold |= _distances.EveryFrame();
            if (!hold) continue;
            GlassLod.Hold();
            Additive.Hold();
        }
    }

    private static void Pass(float seconds)
    {
        for (float end = Time.realtimeSinceStartup + seconds; Time.realtimeSinceStartup < end; Time.realtimeSinceStartup += 0.02f) Frames(1);
    }

    /// <summary>Nothing is worked out again as long as nobody changes anything, and nothing moves.</summary>
    private static void Steady(string when)
    {
        int before = PrefabInfo.Refreshed;
        double sum = Sum();
        Frames(100);
        Check(PrefabInfo.Refreshed == before && Sum() == sum, "all rests " + when + ", " + (PrefabInfo.Refreshed - before) + " worked out again");
    }

    private static bool Close(float a, float b) { return Math.Abs(a - b) < 0.1f; }

    /// <summary>How near trees and things are drawn one by one, when all squares agree.</summary>
    private static string Squares()
    {
        string all = null;
        foreach (RenderGroup g in RenderManager.instance.m_groups)
        {
            if (g == null) continue;
            string one = g.m_layers.m_maxInstanceDistance + "/" + g.m_layers.m_nextLayer.m_maxInstanceDistance;
            if (g.m_layers.m_nextLayer.m_maxRenderDistance != g.m_layers.m_nextLayer.m_maxInstanceDistance) return "things vanish";
            if (all == null) all = one;
            if (all != one) return all + " and " + one;
        }
        return all;
    }

    private static double Sum()
    {
        double sum = 0;
        foreach (PrefabInfo info in PrefabInfo.All)
        {
            TreeInfo t = info as TreeInfo;
            PropInfo p = info as PropInfo;
            NetInfo n = info as NetInfo;
            BuildingInfoBase b = info as BuildingInfoBase;
            BuildingInfo whole = info as BuildingInfo;
            VehicleInfoBase v = info as VehicleInfoBase;
            CitizenInfo c = info as CitizenInfo;
            if (t != null) sum += t.m_lodRenderDistance;
            if (p != null) sum += p.m_lodRenderDistance + p.m_maxRenderDistance;
            if (n != null) sum += n.m_maxPropDistance + n.m_segments[0].m_lodRenderDistance + n.m_nodes[0].m_lodRenderDistance;
            if (b != null) sum += b.m_minLodDistance + b.m_maxLodDistance;
            if (whole != null) sum += whole.m_maxPropDistance;
            if (v != null) sum += v.m_lodRenderDistance + v.m_maxRenderDistance;
            if (c != null) sum += c.m_lodRenderDistance + c.m_maxRenderDistance;
        }
        return sum;
    }
}
