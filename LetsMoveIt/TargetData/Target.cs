using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Buildings;
using StardewValley.Locations;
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

            // Gebäude prüft buildStructure selbst (Gras und Bodenplatten sind dort erlaubt)
            if (TargetObject is Building)
                return false;

            if (BoundingBoxTile.Count > 0)
            {
                foreach (var t in BoundingBoxTile)
                {
                    if (IsTileOccupied(location, t, ignoreSelf))
                        return true;
                }
            }
            else
            {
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
                Furniture furniture => furniture.GetBoundingBox().Intersects(new Rectangle((int)tile.X * 64, (int)tile.Y * 64, 64, 64)),
                ResourceClump resourceClump => resourceClump.occupiesTile((int)tile.X, (int)tile.Y),
                TerrainFeature terrainFeature => terrainFeature.getBoundingBox().Intersects(new Rectangle((int)tile.X * 64, (int)tile.Y * 64, 64, 64)),
                Building building => building.occupiesTile(tile),
                _ => false
            };
        }

        private bool IsTileOccupied(GameLocation location, Vector2 tile, bool ignoreSelf)
        {
            bool furnitureTypePlace = true;
            bool hoeDirt = location.isTileHoeDirt(tile);
            bool blockedBy = location.IsTileBlockedBy(tile);
            if (!location.isTileOnMap(tile))
                return true;

            if (TargetObject is Furniture f)
            {
                if (location is DecoratableLocation decoratableLocation)
                {
                    if (!f.isGroundFurniture() != decoratableLocation.isTileOnWall((int)tile.X, (int)tile.Y))
                        furnitureTypePlace = false;
                }
                else if (!f.isGroundFurniture())
                {
                    furnitureTypePlace = false;
                }
                if (!location.CanPlaceThisFurnitureHere(f))
                {
                    furnitureTypePlace = false;
                }
            }

            if (blockedBy && ignoreSelf && IsOwnTile(location, tile))
                return false;

            if (!furnitureTypePlace)
                return true;

            if (!blockedBy)
                return false;

            if (TargetObject is Crop && hoeDirt)
                return false;

            if (TargetObject is Furniture furniture)
            {
                if (!furniture.isGroundFurniture())
                {
                    tile.Y = furniture.GetModifiedWallTilePosition(location, (int)tile.X, (int)tile.Y);
                    if (!location.IsTileBlockedBy(tile))
                        return false;
                    return true;
                }
                if (furniture.isPassable() && !location.IsTileBlockedBy(tile, CollisionMask.LocationSpecific | CollisionMask.TerrainFeatures | CollisionMask.Flooring))
                    return false;
            }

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
    }
}
