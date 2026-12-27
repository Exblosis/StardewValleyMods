using System.Collections.Generic;
using System.Linq;
using LetsMoveIt.TargetData;
using Microsoft.Xna.Framework;
using StardewValley;
using StardewValley.Buildings;
using StardewValley.Extensions;
using static LetsMoveIt.ConfigUtils;

namespace LetsMoveIt.SelectionUtils
{
    internal class ActiveSelection : AreaSelection
    {
        public Dictionary<Vector2, List<Target>> MultipleTargets { get; protected set; } = [];
        public Target? SingleTarget { get; protected set; }

        public ActiveSelection(GameLocation location, Rectangle area, bool isMultiSelect) : base(location, area, isMultiSelect) { }
        public ActiveSelection(AreaSelection selectedArea) : this(selectedArea.Location, selectedArea.Area, selectedArea.IsMultiSelect) { }

        public static bool TrySelect(GameLocation location, Rectangle area, bool isMultiSelect, out ActiveSelection selection, bool withEntity = false, bool recordHistory = true)
        {
            var active = new ActiveSelection(location, area, isMultiSelect);
            bool found = active.IsMultiSelect
                ? active.SelectMultipleTargets(recordHistory)
                : active.SelectSingleTarget(withEntity, recordHistory);

            if (!found)
            {
                selection = null!;
                return false;
            }
            selection = active;
            return true;
        }

        public static bool TrySelect(AreaSelection selectedArea, out ActiveSelection selection)
        {
            // Reaktivierung: nie erneut in die History schreiben
            return TrySelect(selectedArea.Location, selectedArea.Area, selectedArea.IsMultiSelect, out selection, withEntity: false, recordHistory: false);
        }

        private bool SelectSingleTarget(bool withEntity, bool recordHistory)
        {
            Point map = withEntity ? Mod1.GetGlobalMousePosition() : Point.Zero;
            SingleTarget = Target.Get(Location, Area.GetPosition(), map);
            if (SingleTarget?.TargetObject is null)
            {
                SingleTarget = null;
                return false;
            }
            Mod1.PlaySound();

            bool isEntityTarget = SingleTarget.TargetObject is Farmer or NPC or FarmAnimal;
            if (recordHistory && !isEntityTarget)
                Selection.AddSelectedArea(Location, Area, false);

            return true;
        }

        private bool SelectMultipleTargets(bool recordHistory)
        {
            HashSet<object> seenObjects = [];
            foreach (Vector2 tile in Area.GetVectors())
            {
                List<Target>? targetsOnTile = Target.GetAllTargets(Location, tile, Game1.GlobalToLocal(tile).ToPoint());
                if (targetsOnTile is not null && targetsOnTile.Count > 0)
                {
                    if (!MultipleTargets.TryGetValue(tile, out var list))
                    {
                        list = [];
                        MultipleTargets[tile] = list;
                    }
                    foreach (Target t in targetsOnTile)
                    {
                        if (t.TargetObject is not null && seenObjects.Add(t.TargetObject))
                            list.Add(t);
                    }
                }
            }

            if (MultipleTargets.Count == 0)
                return false;

            var allKeys = MultipleTargets.Keys;
            int minX = (int)allKeys.Min(k => k.X);
            int minY = (int)allKeys.Min(k => k.Y);
            int maxX = (int)allKeys.Max(k => k.X);
            int maxY = (int)allKeys.Max(k => k.Y);
            Area = new Rectangle(minX, minY, maxX - minX + 1, maxY - minY + 1);
            Mod1.PlaySound();

            if (recordHistory)
                Selection.AddSelectedArea(Location, Area, true);

            return true;
        }

        public void TargetAction()
        {
            if (IsMultiSelect)
                MultipleTargetsAction();
            else
                SingleTargetAction();
                
        }
        private void SingleTargetAction()
        {
            bool overwriteTile = Config.OverwriteKey.IsDown();

            if (SingleTarget!.IsOccupied(Game1.currentLocation, Game1.currentCursorTile, ignoreSelf: !Config.CopyMode) && !overwriteTile)
            {
                Game1.playSound("cancel");
                return;
            }

            if (Config.CopyMode)
            {
                SingleTarget.CopyTo(Game1.currentLocation, Game1.currentCursorTile, overwriteTile);
            }
            else
            {
                SingleTarget.MoveTo(Game1.currentLocation, Game1.currentCursorTile, overwriteTile);
                if (SingleTarget.TargetObject is null)
                    Mod1.PlaySound();
                else if (SingleTarget.TargetObject is Crop)
                    Game1.playSound("cancel"); // MoveCrop bleibt bei Fehlschlag stumm
            }
        }
        private void MultipleTargetsAction()
        {
            bool overwriteTile = Config.OverwriteKey.IsDown();

            GameLocation location = Game1.currentLocation;
            Vector2 offset = Game1.currentCursorTile - Area.GetPosition();

            bool success = true;
            if (Config.CopyMode)
                CopyMultipleTargets(location, offset, overwriteTile);
            else
                success = MoveMultipleTargets(location, offset, overwriteTile);

            foreach (var targetList in MultipleTargets.Values)
                targetList.RemoveAll(t => t.TargetObject is null);

            var emptyKeys = MultipleTargets
                .Where(pair => pair.Value.Count == 0)
                .Select(pair => pair.Key)
                .ToList();

            foreach (var key in emptyKeys)
                MultipleTargets.Remove(key);

            if (success)
                Mod1.PlaySound();
            else
                Game1.playSound("cancel");
        }

        private void CopyMultipleTargets(GameLocation location, Vector2 offset, bool overwriteTile)
        {
            foreach (var t in MultipleTargets.Values.SelectMany(list => list))
            {
                Vector2 targetTile = t.TilePosition + offset;
                if (overwriteTile || !t.IsOccupied(location, targetTile))
                    t.CopyTo(location, targetTile, overwriteTile);
            }
        }

        /// <summary>Verschiebt alle Targets, ohne dass sie sich bei Überlappung gegenseitig überschreiben.</summary>
        /// <returns>Ob mindestens ein Target verschoben wurde.</returns>
        private bool MoveMultipleTargets(GameLocation location, Vector2 offset, bool overwriteTile)
        {
            // Das in Bewegungsrichtung vorderste Target zuerst, damit seine Kachel frei ist, bevor das nächste nachrückt.
            // Gebäude zuletzt, weil sie TerrainFeatures unter ihrer Fläche entfernen.
            // Die Sortierung ist stabil: Auf derselben Kachel bleibt die Reihenfolge erhalten (z.B. Boden vor Objekt).
            List<Target> pending = MultipleTargets.Values
                .SelectMany(list => list)
                .OrderBy(t => t.TargetObject is Building)
                .ThenByDescending(t => Vector2.Dot(t.TilePosition, offset))
                .ToList();

            // Wiederholen, solange etwas verschoben wurde: Große Targets können Kacheln für andere freigeben.
            int moved;
            bool anyMoved = false;
            do
            {
                foreach (var t in pending)
                {
                    Vector2 targetTile = t.TilePosition + offset;
                    if (overwriteTile || !t.IsOccupied(location, targetTile, ignoreSelf: true))
                        t.MoveTo(location, targetTile, overwriteTile);
                }
                moved = pending.RemoveAll(t => t.TargetObject is null);
                anyMoved |= moved > 0;
            }
            while (moved > 0 && pending.Count > 0);

            return anyMoved;
        }

        public void RemoveTargetAction()
        {
            SingleTarget?.Remove();
            foreach (var targetList in MultipleTargets.Values)
            {
                foreach (var t in targetList)
                {
                    if (t.TargetObject is not null)
                        t.Remove();
                }
            }
        }
    }
}
