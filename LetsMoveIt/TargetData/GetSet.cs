using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Locations;
using StardewValley.Objects;
using StardewValley.TerrainFeatures;
using static LetsMoveIt.ConfigUtils;
using SObject = StardewValley.Object;

namespace LetsMoveIt.TargetData
{
    internal partial class Target
    {
        /// <summary>Das oberste Target auf der Kachel (Einzelauswahl).</summary>
        /// <param name="map">Mausposition auf der Karte, oder null um Charaktere zu ignorieren.</param>
        public static Target? Get(GameLocation location, Vector2 tile, Point? map)
        {
            try
            {
                Target? entity = map is Point point ? FindEntity(location, tile, point) : null;
                return entity
                    ?? FindOnGround(location, tile).FirstOrDefault()
                    ?? FindGround(location, tile)
                    ?? FindBuilding(location, tile, keepCursorOffset: true);
            }
            catch (System.Exception ex)
            {
                Monitor.Log($"Fehler beim Select: {ex.Message}\n{ex.StackTrace}", LogLevel.Error);
                return null;
            }
        }

        /// <summary>Alle Targets auf der Kachel, von unten nach oben (Mehrfachauswahl, ohne Charaktere).</summary>
        public static List<Target> GetAllTargets(GameLocation location, Vector2 tile)
        {
            try
            {
                List<Target> targets = [];
                // Boden zuerst, damit er beim Platzieren schon liegt
                if (FindGround(location, tile) is Target ground)
                    targets.Add(ground);
                targets.AddRange(FindOnGround(location, tile));
                if (FindBuilding(location, tile, keepCursorOffset: false) is Target building)
                    targets.Add(building);
                return targets;
            }
            catch (System.Exception ex)
            {
                Monitor.Log($"Fehler beim Select: {ex.Message}\n{ex.StackTrace}", LogLevel.Error);
                return [];
            }
        }

        /*********
         * Suche *
         *********/

        /// <summary>NPCs, Tiere und Spieler.</summary>
        private static Target? FindEntity(GameLocation location, Vector2 tile, Point map)
        {
            if (!Config.EnableMoveEntity)
                return null;

            foreach (var c in location.characters)
            {
                if (c.GetBoundingBox().Contains(map))
                    return new Target(c, location, tile);
            }
            foreach (var a in location.animals.Values)
            {
                if (a.GetBoundingBox().Contains(map))
                    return new Target(a, location, tile);
            }
            if (location is Forest forest)
            {
                foreach (var a in forest.marniesLivestock)
                {
                    if (a.GetBoundingBox().Contains(map))
                        return new Target(a, location, tile) { MarniesLivestock = true };
                }
            }
            if (Game1.player.GetBoundingBox().Contains(map))
            {
                Game1.player.forceCanMove();
                return new Target(Game1.player, location, tile);
            }
            return null;
        }

        /// <summary>Alles, was auf dem Boden steht. Reihenfolge = Priorität bei der Einzelauswahl.</summary>
        private static IEnumerable<Target> FindOnGround(GameLocation location, Vector2 tile)
        {
            // Objekte, oder Crop/Bush aus Topf
            if (location.objects.TryGetValue(tile, out var obj))
            {
                if (GetPottedPlant(obj) is object plant)
                    yield return new Target(plant, location, tile);
                else if (IsEnabled(obj))
                    yield return new Target(obj, location, tile);
            }

            // Möbel
            if (Config.EnableMoveObject && Config.EnableMoveFurniture && location.GetFurnitureAt(tile) is Furniture furniture)
                yield return new Target(furniture, location, furniture.TileLocation);

            // ResourceClumps
            foreach (var rc in location.resourceClumps)
            {
                if (rc.occupiesTile((int)tile.X, (int)tile.Y) && IsEnabled(rc))
                    yield return new Target(rc, location, rc.Tile);
            }

            // Crop auf HoeDirt
            if (Config.MoveCropWithoutTile && Config.EnableMoveCrop
                && location.terrainFeatures.TryGetValue(tile, out var tf) && tf is HoeDirt { crop: not null } hoeDirt)
                yield return new Target(hoeDirt.crop, location, tile);

            // LargeTerrainFeatures
            if (location.largeTerrainFeatures is not null)
            {
                foreach (var ltf in location.largeTerrainFeatures)
                {
                    if (ltf.getBoundingBox().Contains((int)tile.X * 64, (int)tile.Y * 64) && IsEnabled(ltf))
                        yield return new Target(ltf, location, ltf.Tile);
                }
            }
        }

        /// <summary>TerrainFeatures (Boden, Ackerland, Gras, Bäume, Teebusch).</summary>
        private static Target? FindGround(GameLocation location, Vector2 tile)
        {
            return location.terrainFeatures.TryGetValue(tile, out var tf) && IsEnabled(tf)
                ? new Target(tf, location, tile)
                : null;
        }

        /// <param name="keepCursorOffset">Gebäude an der angeklickten Stelle festhalten statt oben links.</param>
        private static Target? FindBuilding(GameLocation location, Vector2 tile, bool keepCursorOffset)
        {
            if (!Config.EnableMoveBuilding || location.getBuildingAt(tile) is not { } building || !building.occupiesTile(tile))
                return null;

            Vector2 buildingTile = new(building.tileX.Value, building.tileY.Value);
            return new Target(building, location, buildingTile)
            {
                Name = building.buildingType.Value,
                TileOffset = keepCursorOffset ? tile - buildingTile : Vector2.Zero
            };
        }

        /*****************
         * Config-Filter *
         *****************/

        /// <summary>Die Pflanze im Topf, falls sie getrennt vom Topf verschoben werden soll.</summary>
        private static object? GetPottedPlant(SObject obj)
        {
            if (!Config.MoveCropWithoutIndoorPot || obj is not IndoorPot pot)
                return null;
            if (Config.EnableMoveBush && pot.bush.Value is not null)
                return pot.bush.Value;
            if (Config.EnableMoveCrop && pot.hoeDirt.Value.crop is not null)
                return pot.hoeDirt.Value.crop;
            return null;
        }

        private static bool IsEnabled(SObject obj)
        {
            if (!Config.EnableMoveObject)
                return false;
            if (obj.IsSpawnedObject)
                return Config.EnableMoveCollectibleObject;
            if (obj.isPlaceable())
                return Config.EnableMovePlaceableObject;
            return Config.EnableMoveGeneratedObject;
        }

        private static bool IsEnabled(ResourceClump rc)
        {
            if (!Config.EnableMoveResourceClump)
                return false;
            if (rc is GiantCrop)
                return Config.EnableMoveGiantCrop;

            return rc.parentSheetIndex.Value switch
            {
                ResourceClump.stumpIndex => Config.EnableMoveStump,
                ResourceClump.hollowLogIndex => Config.EnableMoveHollowLog,
                ResourceClump.meteoriteIndex => Config.EnableMoveMeteorite,
                ResourceClump.boulderIndex or ResourceClump.quarryBoulderIndex
                    or ResourceClump.mineRock1Index or ResourceClump.mineRock2Index
                    or ResourceClump.mineRock3Index or ResourceClump.mineRock4Index => Config.EnableMoveBoulder,
                _ => true
            };
        }

        private static bool IsEnabled(TerrainFeature tf)
        {
            if (!Config.EnableMoveTerrainFeature)
                return false;

            return tf switch
            {
                Flooring => Config.EnableMoveFlooring,
                Tree => Config.EnableMoveTree,
                FruitTree => Config.EnableMoveFruitTree,
                Grass => Config.EnableMoveGrass,
                HoeDirt { crop: not null } => Config.EnableMoveFarmland && !Config.MoveCropWithoutTile,
                HoeDirt => Config.EnableMoveFarmland,
                Bush => Config.EnableMoveBush,
                _ => true
            };
        }
    }
}
