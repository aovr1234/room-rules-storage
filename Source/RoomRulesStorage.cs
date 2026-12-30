using System;
using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace RoomRulesStorage
{
    public class Settings : ModSettings
    {
        public bool fillFirst;

        public override void ExposeData()
        {
            Scribe_Values.Look(ref fillFirst, "fillFirst");
        }
    }

    public class RoomRulesMod : Mod
    {
        public static Settings Settings;

        public RoomRulesMod(ModContentPack content) : base(content)
        {
            Settings = GetSettings<Settings>();
            new Harmony("roomrules.storage").PatchAll(typeof(RoomRulesMod).Assembly);
        }

        public override string SettingsCategory() => "Room Rules Storage";

        public override void DoSettingsWindowContents(Rect inRect)
        {
            var list = new Listing_Standard();
            list.Begin(inRect);
            list.CheckboxLabeled("Give new storage one priority step above the stockpile, so items move onto it", ref Settings.fillFirst);
            list.End();
        }
    }

    // Runs before the blueprint spawns, while the stockpile cells under it still exist.
    // Rebuilds and copied settings are applied by the game afterwards, so they still win.
    [HarmonyPatch(typeof(Blueprint), nameof(Blueprint.SpawnSetup))]
    internal static class PlacementPatch
    {
        private static void Prefix(Blueprint __instance, Map map, bool respawningAfterLoad, out bool __state)
        {
            // __state: placed in a storage room. Read now, before the zone cells under it are removed.
            __state = false;
            if (respawningAfterLoad || !(__instance is Blueprint_Storage blueprint) || blueprint.settings == null || blueprint.Faction != Faction.OfPlayer) return;
            try
            {
                __state = StorageLinks.InStorageRoom(blueprint, map);
                RoomRules.Apply(blueprint, blueprint.settings, map);
            }
            catch (Exception e)
            {
                Log.Error("[RoomRulesStorage] Could not copy room rules: " + e);
            }
        }

        // Linking needs the blueprint on the map, so it happens after the spawn.
        private static void Postfix(Blueprint __instance, Map map, bool respawningAfterLoad, bool __state)
        {
            if (respawningAfterLoad || !(__instance is Blueprint_Storage blueprint) || blueprint.Faction != Faction.OfPlayer) return;
            try
            {
                StorageLinks.Link(blueprint, map, __state);
            }
            catch (Exception e)
            {
                Log.Error("[RoomRulesStorage] Could not link storage: " + e);
            }
        }
    }

    // A button on storage that is already built.
    [HarmonyPatch(typeof(Building_Storage), nameof(Building_Storage.GetGizmos))]
    internal static class ButtonPatch
    {
        private static IEnumerable<Gizmo> Postfix(IEnumerable<Gizmo> gizmos, Building_Storage __instance)
        {
            foreach (Gizmo gizmo in gizmos) yield return gizmo;
            if (!__instance.Spawned || __instance.Faction != Faction.OfPlayer) yield break;
            var button = new Command_Action
            {
                defaultLabel = "Apply room rules",
                defaultDesc = "Copy the allowed items and priority of this room's stockpile, or of the nearest other storage if the room has no stockpile left. Linked storage changes together.",
                icon = ContentFinder<Texture2D>.Get("UI/Commands/PasteSettings"),
                action = () =>
                {
                    if (!RoomRules.Apply(__instance, __instance.GetStoreSettings(), __instance.Map))
                    {
                        Messages.Message("No stockpile or other storage here to copy rules from.", __instance, MessageTypeDefOf.RejectInput, false);
                        return;
                    }
                    StorageLinks.Link(__instance, __instance.Map, StorageLinks.InStorageRoom(__instance, __instance.Map));
                }
            };
            yield return button;
        }
    }

    // Joins storage with identical rules in a storage room into one of the game's linked groups.
    internal static class StorageLinks
    {
        public static bool InStorageRoom(Thing storage, Map map)
        {
            Room room = storage.Position.GetRoom(map);
            if (room == null || room.PsychologicallyOutdoors) return false;
            if (room.Role?.Worker is RoomRoleWorker_StoreRoom) return true;
            foreach (IntVec3 cell in room.Cells)
            {
                if (map.zoneManager.ZoneAt(cell) is Zone_Stockpile) return true;
            }
            return false;
        }

        public static void Link(Thing storage, Map map, bool storageRoom)
        {
            var member = (IStorageGroupMember)storage;
            Room room = storage.Position.GetRoom(map);
            if (member.Group != null || member.StorageGroupTag == null || room == null || room.PsychologicallyOutdoors) return;

            IStorageGroupMember best = null;
            int bestScore = int.MaxValue;
            foreach (IntVec3 cell in room.Cells)
            {
                foreach (Thing thing in cell.GetThingList(map))
                {
                    if (thing == storage || thing.Faction != Faction.OfPlayer || !(thing is IStorageGroupMember other)) continue;
                    if (other.StorageGroupTag != member.StorageGroupTag || !Same(other.StoreSettings, member.StoreSettings)) continue;
                    // A room whose zone is gone but already holds a linked group still counts.
                    if (!storageRoom && other.Group == null) continue;
                    // Existing groups first, then the nearest.
                    int score = (cell - storage.Position).LengthHorizontalSquared + (other.Group == null ? 1000000 : 0);
                    if (score < bestScore)
                    {
                        best = other;
                        bestScore = score;
                    }
                }
            }
            if (best == null) return;

            StorageGroup group = best.Group;
            if (group == null)
            {
                group = map.storageGroups.NewGroup();
                group.InitFrom(best);
                best.SetStorageGroup(group);
            }
            member.SetStorageGroup(group);
        }

        private static bool Same(StorageSettings a, StorageSettings b)
        {
            ThingFilter x = a.filter, y = b.filter;
            if (a.Priority != b.Priority || x.AllowedDefCount != y.AllowedDefCount) return false;
            if (x.AllowedHitPointsPercents != y.AllowedHitPointsPercents || x.AllowedQualityLevels != y.AllowedQualityLevels) return false;
            foreach (ThingDef def in x.AllowedThingDefs)
            {
                if (!y.Allows(def)) return false;
            }
            foreach (SpecialThingFilterDef special in DefDatabase<SpecialThingFilterDef>.AllDefsListForReading)
            {
                if (x.Allows(special) != y.Allows(special)) return false;
            }
            return true;
        }
    }

    internal static class RoomRules
    {
        // Copies the room's rules into target. False if there is nothing to copy from.
        public static bool Apply(Thing storage, StorageSettings target, Map map)
        {
            StorageSettings rules = Find(storage, target, map, out bool fromZone);
            if (rules == null) return false;
            target.CopyFrom(rules);
            if (fromZone && RoomRulesMod.Settings.fillFirst && rules.Priority < StoragePriority.Critical)
            {
                target.Priority = rules.Priority + 1;
            }
            return true;
        }

        // Nearest stockpile under or in the same room as the new building, otherwise
        // the nearest storage building in that room.
        private static StorageSettings Find(Thing placed, StorageSettings target, Map map, out bool fromZone)
        {
            fromZone = true;
            CellRect footprint = placed.OccupiedRect();
            foreach (IntVec3 cell in footprint)
            {
                if (map.zoneManager.ZoneAt(cell) is Zone_Stockpile under) return under.settings;
            }

            Room room = placed.Position.GetRoom(map);
            // Outdoors counts as one huge room, so only the cells under the building matter there.
            if (room == null || room.PsychologicallyOutdoors) return null;

            StorageSettings zoneRules = null, buildingRules = null;
            int zoneDistance = int.MaxValue, buildingDistance = int.MaxValue;
            foreach (IntVec3 cell in room.Cells)
            {
                int distance = (cell - placed.Position).LengthHorizontalSquared;
                if (distance < zoneDistance && map.zoneManager.ZoneAt(cell) is Zone_Stockpile zone)
                {
                    zoneRules = zone.settings;
                    zoneDistance = distance;
                }
                if (distance >= buildingDistance) continue;
                foreach (Thing thing in cell.GetThingList(map))
                {
                    if (thing == placed || thing.Faction != Faction.OfPlayer) continue;
                    if (thing is Building_Storage || thing is Blueprint_Storage)
                    {
                        StorageSettings other = ((IStoreSettingsParent)thing).GetStoreSettings();
                        if (other == target) continue; // linked with this one
                        buildingRules = other;
                        buildingDistance = distance;
                        break;
                    }
                }
            }
            if (zoneRules != null) return zoneRules;
            fromZone = false;
            return buildingRules;
        }
    }
}
