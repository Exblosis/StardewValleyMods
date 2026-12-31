using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Buildings;
using StardewValley.Objects;
using StardewValley.TerrainFeatures;
using SObject = StardewValley.Object;

namespace LetsMoveIt.TargetData
{
    internal partial class Target
    {
        private static IMonitor Monitor = null!;

        public string? Name { get; set; }
        public bool MarniesLivestock { get; set; }
        public object? TargetObject { get; private set; }
        public GameLocation TargetLocation { get; private set; } = null!;
        public Vector2 TilePosition { get; private set; }
        public Vector2 TileOffset { get; private set; }

        /// <summary>Relative to Render(tile), used by ResourceClump and TerrainFeature.</summary>
        private readonly HashSet<Vector2> BoundingBoxTile = [];

        /// <summary>Create Empty Target</summary>
        public Target() {}

        /// <summary>Create Simple Target</summary>
        public Target(object obj, GameLocation location, Vector2 tile)
        {
            TargetObject = obj;
            TargetLocation = location ?? throw new ArgumentNullException(nameof(location));
            TilePosition = tile;
        }

        /// <summary>Use in ModEntry.Entry() | Only for set values.</summary>
        public static void Init(IMonitor monitor)
        {
            Monitor = monitor ?? throw new ArgumentNullException(nameof(monitor));
        }

        /// <summary>Prüft, ob das Target auf der Kachel nicht platziert werden kann.</summary>
        /// <param name="location">Die Ziel-Location.</param>
        /// <param name="tile">Die Ziel-Kachel.</param>
        /// <param name="ignoreSelf">Die aktuell vom Target selbst belegten Kacheln als frei behandeln (beim Verschieben).</param>
        public bool IsOccupied(GameLocation location, Vector2 tile, bool ignoreSelf = false)
        {
            if (location == null)
                throw new ArgumentNullException(nameof(location));

            if (BoundingBoxTile.Count > 0)
            {
                foreach (var t in BoundingBoxTile)
                {
                    if (!location.isTileOnMap(t))
                        return true;

                    if (ignoreSelf && IsOwnTile(location, t))
                        continue;

                    if (IsTileOccupied(location, t, ignoreSelf))
                        return true;
                }
            }
            else
            {
                if (!location.isTileOnMap(tile))
                    return true;

                if (ignoreSelf && IsOwnTile(location, tile))
                    return false;

                if (IsTileOccupied(location, tile, ignoreSelf))
                    return true;
            }
            
            return false;
        }

        /// <summary>Ob die Kachel aktuell vom Target selbst belegt ist. Nur für Targets, die mehrere Kacheln groß sein können.</summary>
        private bool IsOwnTile(GameLocation location, Vector2 tile)
        {
            if (location != TargetLocation)
                return false;

            return TargetObject switch
            {
                ResourceClump resourceClump => resourceClump.occupiesTile((int)tile.X, (int)tile.Y),
                LargeTerrainFeature largeTerrainFeature => location.largeTerrainFeatures.Contains(largeTerrainFeature) && largeTerrainFeature.getBoundingBox().Intersects(new Rectangle((int)tile.X * 64, (int)tile.Y * 64, 64, 64)),
                Building building => building.occupiesTile(tile),
                _ => false
            };
        }

        /// <summary>Prüft, ob ein Möbelstück auf der Kachel platziert werden kann.</summary>
        private static bool CanPlaceFurniture(Furniture furniture, GameLocation location, Vector2 tile, bool ignoreSelf)
        {
            bool oldInvisible = furniture.isTemporarilyInvisible;
            List<SObject> hiddenObjects = [];
            try
            {
                // Teppiche unter Objekte legen.
                if (furniture.isPassable())
                {
                    for (int x = 0; x < furniture.getTilesWide(); x++)
                    {
                        for (int y = 0; y < furniture.getTilesHigh(); y++)
                        {
                            if (location.objects.TryGetValue(tile + new Vector2(x, y), out var obj) && !obj.isTemporarilyInvisible)
                            {
                                obj.isTemporarilyInvisible = true;
                                hiddenObjects.Add(obj);
                            }
                        }
                    }

                    // Teppiche unter Möbel legen.
                    if (ignoreSelf)
                    {
                        foreach (var other in location.furniture)
                        {
                            if (!other.isPassable())
                            {
                                other.isTemporarilyInvisible = true;
                                hiddenObjects.Add(other);
                            }
                        }
                    }
                }

                // Nicht begebare Möbel blockieren Spieler und NPCs.
                if (!furniture.isPassable())
                {
                    int top = furniture.GetModifiedWallTilePosition(location, (int)tile.X, (int)tile.Y);
                    for (int x = 0; x < furniture.getTilesWide(); x++)
                    {
                        for (int y = 0; y < furniture.getTilesHigh(); y++)
                        {
                            Vector2 t = new(tile.X + x, top + y);
                            if (location.objects.ContainsKey(t) || location.IsTileOccupiedBy(t, CollisionMask.Characters | CollisionMask.Farmers))
                                return false;
                        }
                    }
                }

                if (ignoreSelf)
                    furniture.isTemporarilyInvisible = true;

                return furniture.canBePlacedHere(location, tile);
            }
            finally
            {
                foreach (var obj in hiddenObjects)
                    obj.isTemporarilyInvisible = false;
                furniture.isTemporarilyInvisible = oldInvisible;
            }
        }

        private bool IsTileOccupied(GameLocation location, Vector2 tile, bool ignoreSelf)
        {
            //bool passable = location.isTilePassable(tile);
            //bool hasCrop = location.isCropAtTile((int)tile.X, (int)tile.Y);
            bool hoeDirt = location.isTileHoeDirt(tile);
            bool blockedBy = location.IsTileBlockedBy(tile);

            if (TargetObject is Furniture furniture)
                return !CanPlaceFurniture(furniture, location, tile, ignoreSelf);

            if (blockedBy)
            {
                if (TargetObject is Crop && hoeDirt)
                    return false;

                if (TargetObject is SObject sObject)
                {
                    if (sObject.IsTapper() && location.terrainFeatures.TryGetValue(tile, out var tf) && tf is Tree)
                    {
                        if (location.IsTileBlockedBy(tile, CollisionMask.Objects))
                            return true;
                        return false;
                    }
                    if (!location.IsTileBlockedBy(tile, ignorePassables: CollisionMask.Flooring | CollisionMask.Furniture))
                        return false;
                }

                return true;
            }
            return false;
        }
    }
}
