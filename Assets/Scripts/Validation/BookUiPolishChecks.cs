#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using CardCards.Battle;
using CardCards.Run;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.UI;

namespace CardCards.Validation
{
    /// <summary>Opt-in book presentation checks; the standalone runner disables the run/save owner before Start.</summary>
    public static class BookUiPolishChecks
    {
        private static readonly string[] ButtonFields = { "standbyButton", "rotateButton", "flipButton", "adjustButton" };
        private static readonly string[] SpriteFields = { "standbyIcon", "rotateIcon", "flipIcon", "adjustIcon" };
        private static readonly string[] ActionNames = { "静置", "旋转", "翻面", "调整" };
        private static readonly int[] ActionCosts = { 0, 1, 2, 1 };

        public static IEnumerator Run(BattleController battle, BattleView view, BattleVerificationReport report,
            string reportPath, Mouse mouse, Keyboard keyboard)
        {
            Require(battle.Phase == BattlePhase.Preparation && battle.Allies.Count > 0,
                "Book checks need the standalone authored preparation.");
            view.CompletePresentationForVerification();
            BattleUnitState actor = battle.Allies[0];
            view.InfoPanel.InspectUnit(actor);
            yield return null; yield return null;
            Canvas.ForceUpdateCanvases();
            VerifyRefinedLayout(view);
            VerifyButtons(view);
            VerifyActionSilhouettes(view, report);
            VerifyActionRaycasts(view, report);
            VerifyGrid(view.BackpackGrid);
            foreach (string field in new[] { "handheldGrid", "wornGrid", "accessoryGrid" })
                VerifyGrid(Read<InventoryGridView>(view.InfoPanel, field));
            report.checks.Add("Expanded book projection: the larger painted backpack retains its authored 5x3/fifteen-cell capacity; all cell centers and three equipment slots reverse-map at 0.73/1/1.27 Canvas-relative scales; empty triangles inside the tilted bounding box reject hits");
            report.checks.Add("Four supplied operation icons are bound in standby/rotate/flip/adjust order; labels and AP numerals stay hidden after Refresh; button target graphics remain their icon images");
            report.checks.Add("Refined layout: book painting and its character controls retain their 67-pixel downward offset; the 421x235 backpack/frame retains its left/page offset and reaches Canvas (1050,417) at its upper right and (1089,652) at its lower right; four operation controls remain 96x80; repeated layout application does not accumulate movement");
            yield return Capture(view, report, reportPath, "BookUiPolish-01-clean-preparation");

            for (int index = 0; index < ButtonFields.Length; index++)
            {
                view.InfoPanel.CloseTooltip();
                yield return Move(mouse, Center(Read<Button>(view, ButtonFields[index]).transform));
                Require(view.InfoPanel.Tooltip.IsVisible && view.InfoPanel.Tooltip.Title.Contains(ActionNames[index]) &&
                    Read<Text>(view.InfoPanel.Tooltip, "bodyText").text.Contains(ActionCosts[index] + " AP"),
                    "Hover must retain the action name and AP cost: " + ActionNames[index]);
            }
            report.checks.Add("Real isolated Input System pointer hover opens the name and AP description for all four icon-only controls, including disabled preparation actions");
            yield return Move(mouse, new Vector2(8f, Screen.height - 8f));
            view.InfoPanel.CloseTooltip();

            RunController run = UnityEngine.Object.FindObjectOfType<RunController>(true);
            Require(run != null && !run.IsInitialized && !run.gameObject.activeInHierarchy,
                "The targeted suite must not initialize or access player saves.");
            EquipmentInstance sword = Grant(battle, run.Chapter.FindEquipment("equipment_ironsword"));
            EquipmentInstance dagger = Grant(battle, run.Chapter.FindEquipment("equipment_dagger"));
            EquipmentInstance armor = Grant(battle, run.Chapter.FindEquipment("equipment_leatherarmor"));
            EquipmentInstance charm = Grant(battle, run.Chapter.FindEquipment("equipment_charm"));
            InventoryGridView hand = Read<InventoryGridView>(view.InfoPanel, "handheldGrid");
            InventoryGridView worn = Read<InventoryGridView>(view.InfoPanel, "wornGrid");
            InventoryGridView accessory = Read<InventoryGridView>(view.InfoPanel, "accessoryGrid");

            yield return Drag(view, sword, hand, 0, 0, true, mouse, report, reportPath);
            yield return Drag(view, armor, worn, 0, 0, true, mouse, report);
            yield return Drag(view, charm, accessory, 0, 0, true, mouse, report);
            Require(sword.Grid == hand.Grid && armor.Grid == worn.Grid && charm.Grid == accessory.Grid,
                "The three actual projected equipment targets did not equip their matching cutouts.");
            foreach (EquipmentItemView item in view.GetComponentsInChildren<EquipmentItemView>())
                VerifyEquipmentCutout(item, "Prepared equipment/backpack");
            yield return Capture(view, report, reportPath, "BookUiPolish-02-equipped-cutouts");

            int returnX = dagger.X, returnY = dagger.Y;
            int health = actor.CurrentHealth, maximum = actor.MaxHealth;
            yield return Drag(view, dagger, hand, 0, 0, true, mouse, report);
            int expectedMaximum = Mathf.Max(1, maximum + dagger.Definition.health - sword.Definition.health);
            int expectedHealth = health == maximum ? expectedMaximum : Mathf.Min(health, expectedMaximum);
            string swapDiagnostic = "Book swap: incoming=" + dagger.Id + "@" + dagger.Grid?.Name + ":" + dagger.X + "," + dagger.Y
                + ", displaced=" + sword.Id + "@" + sword.Grid?.Name + ":" + sword.X + "," + sword.Y
                + ", expectedReturn=" + returnX + "," + returnY + ", health=" + health + "/" + maximum
                + " -> " + actor.CurrentHealth + "/" + actor.MaxHealth + ", expected=" + expectedHealth + "/" + expectedMaximum;
            report.inputDiagnostics.Add(swapDiagnostic);
            Require(dagger.Grid == hand.Grid, "Same-slot drag swap did not equip the incoming instance. " + swapDiagnostic);
            Require(sword.Grid == battle.Backpack && sword.X == returnX && sword.Y == returnY,
                "Same-slot drag swap did not return the displaced instance to the incoming item's original cell. " + swapDiagnostic);
            Require(actor.CurrentHealth == expectedHealth && actor.MaxHealth == expectedMaximum,
                "Same-slot drag swap did not preserve the approved full-health/equipment-health rule. " + swapDiagnostic);
            report.checks.Add("Real pointer drag equips all three types; same-slot handheld swap atomically returns the displaced instance to the source backpack cell, recalculates the health bonus and keeps a previously full-health character full");

            string beforeRejected = Resources(battle);
            yield return Drag(view, sword, worn, 0, 0, false, mouse, report);
            Require(beforeRejected == Resources(battle), "Wrong-slot drop changed the inventory or battle resources.");
            yield return Drag(view, sword, null, 0, 0, false, mouse, report);
            Require(beforeRejected == Resources(battle), "Outside-grid drop changed the inventory or battle resources.");
            Vector2 upperExtension = ExpandedBackpackPoint(view.BackpackGrid, new Vector2(380f, -35f), 4, 0);
            yield return Drag(view, sword, view.BackpackGrid, 4, 0, true, mouse, report, reportPath, upperExtension);
            Require(sword.Grid == battle.Backpack && sword.X == 4 && sword.Y == 0,
                "A real drop into the added upper-right backpack area did not transfer to cell 4,0.");
            Vector2 lowerExtension = ExpandedBackpackPoint(view.BackpackGrid, new Vector2(414f, -205f), 4, 2);
            yield return Drag(view, sword, view.BackpackGrid, 4, 2, true, mouse, report, reportPath, lowerExtension);
            Require(sword.Grid == battle.Backpack && sword.X == 4 && sword.Y == 2,
                "A real drop into the added lower-right backpack area did not transfer to cell 4,2.");
            report.checks.Add("Real off-center drags into the added upper-right and lower-right areas outside the old backpack silhouette reverse-map to cells 4,0 and 4,2, show valid projected previews and transfer the same equipment instance; wrong-slot/outside drops preserve resources; release clears ghost/preview/drag state and the held texture point follows the pointer");

            yield return new WaitForSecondsRealtime(.36f);
            yield return DoubleClick(mouse, Find(view, dagger).Source.CellScreenCenter(dagger.X, dagger.Y));
            Require(dagger.Grid == battle.Backpack, "Double-click did not unequip the same instance.");
            yield return new WaitForSecondsRealtime(.36f);
            yield return DoubleClick(mouse, Find(view, dagger).Source.CellScreenCenter(dagger.X, dagger.Y));
            Require(dagger.Grid == hand.Grid, "Double-click did not re-equip the same instance.");
            report.checks.Add("Real double-click equip/unequip still works through transparent projected item hit areas");

            Require(battle.TryEquipSkill(actor, run.Chapter.FindSkill("blessing_mirror_blade"), out string error), error);
            yield return Click(mouse, CardPoint(view, actor));
            Require(battle.SelectedAlly == actor, "Real actor selection failed before preparation cancellation.");
            yield return Click(mouse, CardFormationChecks.BattlefieldEmptyPoint(view));
            Require(battle.SelectedAlly == null && battle.Phase == BattlePhase.Preparation,
                "Blank preparation click did not cancel selection.");
            yield return Click(mouse, Center(Read<Button>(view, "endTurnButton").transform));
            view.CompletePresentationForVerification();
            yield return null; yield return null;
            Require(battle.Phase == BattlePhase.PlayerTurn, "Start battle icon fixture did not enter the player turn.");
            VerifyButtons(view);
            yield return Click(mouse, CardPoint(view, actor));
            string beforeCancel = Resources(battle);
            yield return Move(mouse, Center(Read<Button>(view, "flipButton").transform));
            yield return Capture(view, report, reportPath, "BookUiPolish-03-operation-tooltip");
            yield return Click(mouse, Center(Read<Button>(view, "flipButton").transform));
            Require(battle.Phase == BattlePhase.SelectingTarget, "The supplied flip icon did not open target selection.");
            yield return Click(mouse, CardFormationChecks.BattlefieldEmptyPoint(view));
            Require(battle.Phase == BattlePhase.PlayerTurn && battle.SelectedAlly == null && beforeCancel == Resources(battle),
                "Blank cancellation changed AP, health, shield, posture, operation marks, healing charges or equipment.");
            yield return Click(mouse, Center(Read<Button>(view, "adjustButton").transform));
            Require(battle.Phase == BattlePhase.Reorganizing, "The supplied adjust icon did not enter equipment adjustment.");
            VerifyButtons(view);
            view.InfoPanel.CloseTooltip();
            yield return Move(mouse, new Vector2(8f, Screen.height - 8f));
            yield return Move(mouse, Center(Read<Button>(view, "adjustButton").transform));
            Require(view.InfoPanel.Tooltip.IsVisible && Read<Text>(view.InfoPanel.Tooltip, "bodyText").text.Contains("退出整顿 · 0 AP"),
                "Adjustment exit tooltip lost its free-exit explanation.");
            yield return Capture(view, report, reportPath, "BookUiPolish-04-adjustment-exit");
            int exitAp = battle.ActionPoints;
            yield return Click(mouse, Center(Read<Button>(view, "adjustButton").transform));
            Require(battle.Phase == BattlePhase.PlayerTurn && battle.ActionPoints == exitAp,
                "The icon did not exit adjustment for free.");
            VerifyButtons(view);
            report.checks.Add("Real icon start/flip/adjust/exit clicks preserve the existing action flow; blank preparation and pending-target clicks cancel selection without spending resources; adjust exit remains free and labels stay absent across state changes");
            report.warnings.Add("Targeted book UI suite uses an isolated virtual Input System mouse/keyboard and authored runtime-only inventory; no run/save service is initialized. The start-turn banner is completed explicitly for fixture timing; physical mouse feel and art preference still require human review.");
        }

        private static void VerifyButtons(BattleView view)
        {
            Component presentation = view.GetComponent("BookUiPresentation");
            Require(presentation != null, "Book presentation component is not attached to the actual battle Canvas.");
            var centers = new Vector2[ButtonFields.Length];
            for (int index = 0; index < ButtonFields.Length; index++)
            {
                Button button = Read<Button>(view, ButtonFields[index]);
                Require(button != null && button.gameObject.activeInHierarchy && button.image != null &&
                    button.image.sprite == Read<Sprite>(presentation, SpriteFields[index]) && button.image.sprite != null &&
                    ReferenceEquals(button.targetGraphic, button.image), "Supplied action icon binding is incorrect: " + ButtonFields[index]);
                foreach (Text label in button.GetComponentsInChildren<Text>(true))
                    Require(!label.gameObject.activeInHierarchy || !label.enabled || string.IsNullOrEmpty(label.text),
                        "Icon-only action retained a visible name/AP label: " + ButtonFields[index]);
                centers[index] = Center(button.transform);
            }
            Require(centers[0].x < centers[1].x && centers[2].x < centers[3].x &&
                centers[0].y > centers[2].y && centers[1].y > centers[3].y,
                "The two operation rows no longer follow standby/rotate then flip/adjust order.");
        }

        private static void VerifyRefinedLayout(BattleView view)
        {
            RectTransform canvas = (RectTransform)view.transform;
            RectTransform surface = canvas.Find("BookSurface") as RectTransform;
            RectTransform info = canvas.Find("BookInfo") as RectTransform;
            Require(surface != null && info != null, "Book painting and controls are not bound to the actual Canvas.");
            Vector2 surfaceCenter = CanvasPoint(canvas, surface, surface.rect.center);
            Vector2 infoCenter = CanvasPoint(canvas, info, info.rect.center);
            Require((surfaceCenter - new Vector2(640f, 427f)).sqrMagnitude < .1f &&
                (infoCenter - surfaceCenter).sqrMagnitude < .1f,
                "The painting and character controls did not move down together by 67 Canvas pixels.");
            RectTransform backpack = view.BackpackGrid.Rect;
            Vector2 backpackTopLeft = CanvasPoint(canvas, backpack, new Vector2(backpack.rect.xMin, backpack.rect.yMax));
            Require((backpackTopLeft - new Vector2(668f, 417f)).sqrMagnitude < .1f,
                "The backpack/frame did not move left 20 pixels and down with the page.");
            Require((backpack.sizeDelta - new Vector2(421f, 235f)).sqrMagnitude < .1f,
                "The expanded backpack/frame does not use the requested 421x235 display bounds.");
            InventoryGridView grid = view.BackpackGrid;
            Vector2 cell = Read<Vector2>(grid, "cellSize");
            Vector2 logicalSize = new Vector2((grid.Grid.Width - 1) * grid.CellStep.x + cell.x,
                (grid.Grid.Height - 1) * grid.CellStep.y + cell.y);
            Vector2 upperRight = CanvasPoint(canvas, backpack, grid.GridToLocal(new Vector2(logicalSize.x, 0f)));
            Vector2 lowerRight = CanvasPoint(canvas, backpack, grid.GridToLocal(logicalSize));
            Require((upperRight - new Vector2(1050f, 417f)).sqrMagnitude < .1f &&
                (lowerRight - new Vector2(1089f, 652f)).sqrMagnitude < .1f,
                "The backpack mesh does not reach the marked upper-right/lower-right Canvas positions.");
            foreach (string field in ButtonFields)
                Require((((RectTransform)Read<Button>(view, field).transform).sizeDelta - new Vector2(96f, 80f)).sqrMagnitude < .1f,
                    "The supplied operation art did not grow to the requested control size: " + field);
            view.ApplyPlaytestLayout();
            view.ApplyPlaytestLayout();
            Canvas.ForceUpdateCanvases();
            Require((CanvasPoint(canvas, surface, surface.rect.center) - surfaceCenter).sqrMagnitude < .1f &&
                (CanvasPoint(canvas, info, info.rect.center) - infoCenter).sqrMagnitude < .1f &&
                (CanvasPoint(canvas, backpack, new Vector2(backpack.rect.xMin, backpack.rect.yMax)) - backpackTopLeft).sqrMagnitude < .1f,
                "Repeated layout refresh accumulates an additional book or inventory offset.");
        }

        private static void VerifyActionSilhouettes(BattleView view, BattleVerificationReport report)
        {
            Sprite reference = Read<Button>(view, ButtonFields[0]).image.sprite;
            Require(reference.texture.isReadable, "Operation silhouette inspection needs readable source alpha.");
            Color32[] referencePixels = reference.texture.GetPixels32();
            Rect referenceRect = reference.rect;
            int width = Mathf.RoundToInt(referenceRect.width), height = Mathf.RoundToInt(referenceRect.height);
            int referenceX = Mathf.RoundToInt(referenceRect.x), referenceY = Mathf.RoundToInt(referenceRect.y);
            for (int index = 1; index < ButtonFields.Length; index++)
            {
                Sprite sprite = Read<Button>(view, ButtonFields[index]).image.sprite;
                Require(sprite.texture.isReadable && Mathf.RoundToInt(sprite.rect.width) == width &&
                    Mathf.RoundToInt(sprite.rect.height) == height,
                    "All four operation silhouettes must use the same source canvas: " + ButtonFields[index]);
                Color32[] pixels = sprite.texture.GetPixels32();
                int sourceX = Mathf.RoundToInt(sprite.rect.x), sourceY = Mathf.RoundToInt(sprite.rect.y);
                int differentInteriorPixels = 0;
                for (int y = 0; y < height; y++)
                    for (int x = 0; x < width; x++)
                    {
                        Color32 original = referencePixels[(referenceY + y) * reference.texture.width + referenceX + x];
                        Color32 actual = pixels[(sourceY + y) * sprite.texture.width + sourceX + x];
                        Require(Mathf.Abs(actual.a - original.a) <= 1,
                            "An operation's outer silhouette differs from standby at source pixel " + x + "," + y + ": " + ButtonFields[index]);
                        if (actual.a >= 204 && original.a >= 204 &&
                            Mathf.Max(Mathf.Abs(actual.r - original.r), Mathf.Abs(actual.g - original.g),
                                Mathf.Abs(actual.b - original.b)) > 12)
                            differentInteriorPixels++;
                    }
                Require(differentInteriorPixels >= 32,
                    "A unified operation button lost its distinct interior symbol: " + ButtonFields[index]);
                report.inputDiagnostics.Add(ButtonFields[index] + ": same alpha silhouette as standby (within one byte); " +
                    differentInteriorPixels + " opaque interior pixels retain a distinct RGB symbol.");
            }
            report.checks.Add("All four operation sprites share the standby button's source canvas and alpha silhouette within one byte; rotate/flip/adjust retain visibly different interior RGB symbols");
        }

        private static Vector2 ExpandedBackpackPoint(InventoryGridView grid, Vector2 local, int x, int y)
        {
            // Probe the newly painted area, independently of the grid's center/projection helper.
            Vector2[] previousOutline = { Vector2.zero, new Vector2(343f, 0f),
                new Vector2(418f, -239f), new Vector2(0f, -239f) };
            Vector2[] expandedOutline = { Vector2.zero, new Vector2(382f, 0f),
                new Vector2(421f, -235f), new Vector2(0f, -235f) };
            Require(!Inside(previousOutline, local) && Inside(expandedOutline, local),
                "Expanded backpack drop fixture is not outside the previous silhouette and inside the marked one.");
            Vector2 screen = RectTransformUtility.WorldToScreenPoint(null, grid.Rect.TransformPoint(local));
            Require(grid.TryGetCell(screen, null, out int hitX, out int hitY) && hitX == x && hitY == y,
                "The added backpack area does not map to the intended rightmost cell.");
            return screen;
        }

        private static void VerifyActionRaycasts(BattleView view, BattleVerificationReport report)
        {
            Canvas.ForceUpdateCanvases();
            foreach (string field in ButtonFields)
            {
                Button button = Read<Button>(view, field);
                Image image = button.image;
                Sprite sprite = image.sprite;
                Texture2D texture = sprite.texture;
                Require(texture.isReadable && image.alphaHitTestMinimumThreshold > 0f,
                    "Overlapping action padding requires readable alpha-based hit filtering: " + field);
                RectTransform rect = image.rectTransform;
                Rect drawing = rect.rect;
                float ratio = sprite.rect.width / sprite.rect.height;
                if (image.preserveAspect)
                {
                    if (ratio > drawing.width / drawing.height)
                    {
                        float height = drawing.width / ratio;
                        drawing.y += (drawing.height - height) * rect.pivot.y;
                        drawing.height = height;
                    }
                    else
                    {
                        float width = drawing.height * ratio;
                        drawing.x += (drawing.width - width) * rect.pivot.x;
                        drawing.width = width;
                    }
                }
                Rect source = sprite.rect;
                Color32[] pixels = texture.GetPixels32();
                int sourceX = Mathf.RoundToInt(source.x), sourceY = Mathf.RoundToInt(source.y);
                int widthPixels = Mathf.RoundToInt(source.width), heightPixels = Mathf.RoundToInt(source.height);
                var probes = new List<Vector2>();
                foreach (Vector2 target in new[] { new Vector2(.5f, .5f), new Vector2(0f, .5f),
                    new Vector2(1f, .5f), new Vector2(.5f, 0f), new Vector2(.5f, 1f) })
                {
                    float best = float.PositiveInfinity;
                    Vector2 chosen = Vector2.zero;
                    // Stay a pixel inside the solid painted silhouette so antialiasing cannot make the probe ambiguous.
                    for (int y = 1; y < heightPixels - 1; y++)
                        for (int x = 1; x < widthPixels - 1; x++)
                        {
                            bool solid = true;
                            for (int dy = -1; dy <= 1 && solid; dy++)
                                for (int dx = -1; dx <= 1; dx++)
                                    if (pixels[(sourceY + y + dy) * texture.width + sourceX + x + dx].a < 204)
                                    { solid = false; break; }
                            if (!solid) continue;
                            Vector2 uv = new Vector2((x + .5f) / widthPixels, (y + .5f) / heightPixels);
                            float distance = (uv - target).sqrMagnitude;
                            if (distance >= best) continue;
                            best = distance; chosen = uv;
                        }
                    Require(!float.IsPositiveInfinity(best), "Action art has no stable opaque silhouette: " + field);
                    probes.Add(chosen);
                }
                foreach (Vector2 uv in probes)
                {
                    Vector2 local = new Vector2(Mathf.Lerp(drawing.xMin, drawing.xMax, uv.x),
                        Mathf.Lerp(drawing.yMin, drawing.yMax, uv.y));
                    Vector2 point = RectTransformUtility.WorldToScreenPoint(null, rect.TransformPoint(local));
                    List<RaycastResult> hits = ActionRaycasts(point);
                    string top = hits.Count == 0 ? "none" : hits[0].gameObject.name;
                    Require(hits.Count > 0 && BelongsToButton(hits[0], button),
                        "An opaque center/edge of " + field + " is blocked by " + top + " at source UV " + uv + ".");
                }
                foreach (Vector2 corner in new[] { new Vector2(.01f, .01f), new Vector2(.99f, .01f),
                    new Vector2(.01f, .99f), new Vector2(.99f, .99f) })
                {
                    Vector2 local = new Vector2(Mathf.Lerp(rect.rect.xMin, rect.rect.xMax, corner.x),
                        Mathf.Lerp(rect.rect.yMin, rect.rect.yMax, corner.y));
                    Vector2 point = RectTransformUtility.WorldToScreenPoint(null, rect.TransformPoint(local));
                    Require(!image.IsRaycastLocationValid(point, null),
                        "A transparent outer corner of " + field + " still accepts its own alpha hit.");
                    foreach (RaycastResult hit in ActionRaycasts(point))
                        Require(!BelongsToButton(hit, button),
                            "A transparent outer corner remains in actual Canvas raycast results: " + field);
                }
                report.inputDiagnostics.Add(field + ": real Canvas raycasts hit five solid center/cardinal-edge probes; four transparent outer corners reject the button.");
            }
            report.checks.Add("Four enlarged operation images: actual Canvas raycasts at twenty opaque center/edge points hit the intended button through neighboring transparent padding; sixteen outer transparent corners reject their own button, using readable sprite alpha");
        }

        private static List<RaycastResult> ActionRaycasts(Vector2 point)
        {
            var hits = new List<RaycastResult>();
            EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current) { position = point }, hits);
            return hits;
        }

        private static bool BelongsToButton(RaycastResult hit, Button button)
            => hit.gameObject == button.gameObject || hit.gameObject.transform.IsChildOf(button.transform);

        private static Vector2 CanvasPoint(RectTransform canvas, RectTransform target, Vector2 point)
        {
            Vector3 local = canvas.InverseTransformPoint(target.TransformPoint(point));
            return new Vector2(local.x - canvas.rect.xMin, canvas.rect.yMax - local.y);
        }

        private static void VerifyGrid(InventoryGridView grid)
        {
            Require(grid != null && grid.HasBookProjection && grid.Grid != null, "An actual book grid has no perspective binding.");
            Require(grid.Grid.Owner != null || grid.Grid.Width == 5 && grid.Grid.Height == 3,
                "The supplied 4x4 reference must not change the approved 5x3 backpack capacity.");
            Vector3 original = grid.Rect.localScale;
            try
            {
                foreach (float scale in new[] { .73f, 1f, 1.27f })
                {
                    grid.Rect.localScale = original * scale;
                    for (int y = 0; y < grid.Grid.Height; y++)
                        for (int x = 0; x < grid.Grid.Width; x++)
                            Require(grid.TryGetCell(grid.CellScreenCenter(x, y), null, out int hitX, out int hitY) && hitX == x && hitY == y,
                                "Scaled projected grid center reverse-mapped to a different cell.");
                    Vector2 cell = Read<Vector2>(grid, "cellSize");
                    Vector2 size = new Vector2((grid.Grid.Width - 1) * grid.CellStep.x + cell.x,
                        (grid.Grid.Height - 1) * grid.CellStep.y + cell.y);
                    Vector2[] corners = { grid.GridToLocal(Vector2.zero), grid.GridToLocal(new Vector2(size.x, 0f)),
                        grid.GridToLocal(size), grid.GridToLocal(new Vector2(0f, size.y)) };
                    Vector2 minimum = corners[0], maximum = corners[0];
                    foreach (Vector2 corner in corners) { minimum = Vector2.Min(minimum, corner); maximum = Vector2.Max(maximum, corner); }
                    int rejectedTriangles = 0;
                    foreach (Vector2 candidate in new[] { minimum, maximum, new Vector2(minimum.x, maximum.y), new Vector2(maximum.x, minimum.y) })
                    {
                        Vector2 point = Vector2.Lerp(candidate, (minimum + maximum) * .5f, .002f);
                        if (Inside(corners, point)) continue;
                        Vector2 screen = RectTransformUtility.WorldToScreenPoint(null, grid.Rect.TransformPoint(point));
                        Require(!grid.TryGetCell(screen, null, out _, out _), "The empty triangle in a tilted grid's bounding box accepted a drop.");
                        rejectedTriangles++;
                    }
                    Require(rejectedTriangles > 0, "The perspective fixture has no nonrectangular edges to exercise.");
                }
            }
            finally { grid.Rect.localScale = original; }
        }

        public static void VerifyEquipmentCutout(EquipmentItemView item, string operation)
        {
            Image background = Read<Image>(item, "background");
            Image icon = Read<Image>(item, "icon");
            Text label = Read<Text>(item, "label");
            Require(background != null && background.color.a <= .001f && icon != null && icon.enabled &&
                icon.sprite == item.Item.Definition.icon && icon.sprite != null && !icon.raycastTarget &&
                label != null && !label.enabled && !label.raycastTarget && icon.GetComponent<BookPageMeshEffect>() != null,
                operation + ": equipment cutout has a painted square, wrong/missing art, visible label or missing page projection.");
            Canvas.ForceUpdateCanvases();
            // GetMesh returns the CanvasRenderer-owned mesh in Unity 2022; read it without destroying it.
            Mesh mesh = icon.canvasRenderer.GetMesh();
            Require(mesh != null && mesh.vertexCount > 0, operation + ": projected icon produced no actual Canvas mesh.");
            foreach (Vector3 vertex in mesh.vertices)
            {
                Vector2 screen = RectTransformUtility.WorldToScreenPoint(null, icon.transform.TransformPoint(vertex));
                Require(item.Source.TryGetCell(screen, null, out int x, out int y) && x == item.Item.X && y == item.Item.Y,
                    operation + ": an actual projected icon vertex escaped its inventory cell.");
            }
            if (item.Source.Grid.Owner != null)
            {
                Vector2 cell = Read<Vector2>(item.Source, "cellSize");
                Rect sprite = icon.sprite.rect;
                float oldFit = Mathf.Min((cell.x - 18f) / sprite.width, (cell.y - 18f) / sprite.height);
                Vector2 oldSize = sprite.size * oldFit;
                Vector2 center = new Vector2(item.Item.X * item.Source.CellStep.x + cell.x * .5f,
                    item.Item.Y * item.Source.CellStep.y + cell.y * .5f);
                Vector2 half = oldSize * .5f;
                Vector2[] oldQuad = { item.Source.GridToLocal(center - half),
                    item.Source.GridToLocal(center + new Vector2(half.x, -half.y)),
                    item.Source.GridToLocal(center + half),
                    item.Source.GridToLocal(center + new Vector2(-half.x, half.y)) };
                float previousArea = 0f;
                for (int index = 0; index < oldQuad.Length; index++)
                    previousArea += Cross(oldQuad[index], oldQuad[(index + 1) % oldQuad.Length]);
                previousArea = Mathf.Abs(previousArea) * .5f;
                float currentArea = 0f;
                Vector3[] vertices = mesh.vertices;
                int[] triangles = mesh.triangles;
                for (int index = 0; index < triangles.Length; index += 3)
                {
                    Vector2 a = item.Source.Rect.InverseTransformPoint(icon.transform.TransformPoint(vertices[triangles[index]]));
                    Vector2 b = item.Source.Rect.InverseTransformPoint(icon.transform.TransformPoint(vertices[triangles[index + 1]]));
                    Vector2 c = item.Source.Rect.InverseTransformPoint(icon.transform.TransformPoint(vertices[triangles[index + 2]]));
                    currentArea += Mathf.Abs(Cross(b - a, c - a)) * .5f;
                }
                Require(currentArea > previousArea * 1.4f,
                    operation + ": equipped icon did not materially grow from the previous nine-pixel inset.");
            }
        }

        private static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;

        private static IEnumerator Drag(BattleView view, EquipmentInstance item, InventoryGridView target, int x, int y,
            bool valid, Mouse mouse, BattleVerificationReport report, string reportPath = null, Vector2? dropPoint = null)
        {
            yield return null; yield return null;
            view.InfoPanel.CloseTooltip();
            EquipmentItemView source = Find(view, item);
            Vector2 start = source.Source.CellScreenCenter(item.X, item.Y) + new Vector2(3f, -2f);
            Canvas.ForceUpdateCanvases();
            Require(TryMapMeshPoint(Read<Image>(source, "icon"), start, false, out Vector2 heldUv),
                "The off-center drag fixture did not press a visible equipment texture point.");
            Vector2 end = dropPoint ?? (target == null ? new Vector2(Screen.width * .5f, Screen.height - 12f) : target.CellScreenCenter(x, y));
            yield return Move(mouse, start);
            InputSystem.QueueStateEvent(mouse, new MouseState { position = start }.WithButton(MouseButton.Left));
            yield return null; yield return null;
            for (int step = 1; step <= 6; step++)
            {
                InputSystem.QueueStateEvent(mouse, new MouseState { position = Vector2.Lerp(start, end, step / 6f) }.WithButton(MouseButton.Left));
                yield return null; yield return null;
            }
            Require(source.IsDragging && view.IsDraggingEquipment, "Actual off-center pointer motion did not start equipment dragging.");
            RectTransform ghost = Read<RectTransform>(source, "ghost");
            Require(ghost != null && ghost.GetComponent<Image>().color.a <= .001f &&
                !ghost.GetComponent<CanvasGroup>().blocksRaycasts && !ghost.GetComponent<CanvasGroup>().interactable,
                "A drag ghost painted a square background or blocked its destination.");
            Canvas.ForceUpdateCanvases();
            Image ghostIcon = ghost.Find("Icon").GetComponent<Image>();
            Require(ghostIcon.GetComponent<BookPageMeshEffect>() != null &&
                TryMapMeshPoint(ghostIcon, heldUv, true, out Vector2 heldScreen) && Vector2.Distance(heldScreen, end) < 2f,
                "The actual equipment texture point under the original grab moved away from the pointer on the projected ghost.");
            if (target != null)
            {
                Require(ReferenceEquals(Read<InventoryGridView>(source, "hoveredGrid"), target) && Read<int>(source, "hoveredX") == x &&
                    Read<int>(source, "hoveredY") == y && Read<bool>(source, "validPlacement") == valid,
                    "The actual pointer selected a different cell/validity than the projected preview.");
                Image preview = Read<Image>(target, "placementPreview");
                Require(preview != null && preview.gameObject.activeInHierarchy && preview.GetComponent<BookPageMeshEffect>() != null &&
                    (valid ? preview.color.g > preview.color.r : preview.color.r > preview.color.g),
                    "The projected drag destination lost its green/red preview.");
            }
            else Require(Read<InventoryGridView>(source, "hoveredGrid") == null, "Outside drop unexpectedly hit a book grid.");
            if (reportPath != null) yield return Capture(view, report, reportPath, "BookUiPolish-drag-" + item.Definition.contentId);
            InputSystem.QueueStateEvent(mouse, new MouseState { position = end });
            yield return null; yield return null;
            Require(!view.IsDraggingEquipment && !source.IsDragging && Read<RectTransform>(source, "ghost") == null,
                "Real release retained drag/ghost state.");
            if (target != null)
                Require(!Read<Image>(target, "placementPreview").gameObject.activeSelf, "Real release retained its placement preview.");
            report.inputDiagnostics.Add("Book actual Input System off-center drag: " + item.Definition.contentId + " -> " +
                (target == null ? "outside" : target.Grid.Name + " " + x + "," + y) + ", expectedValid=" + valid);
        }

        private static EquipmentInstance Grant(BattleController battle, EquipmentDefinition definition)
        {
            Require(definition != null && definition.icon != null, "Book fixture requires an authored equipment cutout.");
            Require(battle.TryGrantEquipment(definition, out string error), error);
            return battle.Backpack.Placements[battle.Backpack.Placements.Count - 1].Item;
        }

        // Check the actual uGUI triangles, independently of the projection or grab-offset helpers.
        private static bool TryMapMeshPoint(Image image, Vector2 point, bool fromTexture, out Vector2 mapped)
        {
            mapped = Vector2.zero;
            Mesh mesh = image.canvasRenderer.GetMesh();
            if (mesh == null) return false;
            Vector3[] vertices = mesh.vertices;
            Vector2[] uv = mesh.uv;
            int[] triangles = mesh.triangles;
            for (int triangle = 0; triangle < triangles.Length; triangle += 3)
            {
                int i = triangles[triangle], j = triangles[triangle + 1], k = triangles[triangle + 2];
                Vector2 screenI = RectTransformUtility.WorldToScreenPoint(null, image.transform.TransformPoint(vertices[i]));
                Vector2 screenJ = RectTransformUtility.WorldToScreenPoint(null, image.transform.TransformPoint(vertices[j]));
                Vector2 screenK = RectTransformUtility.WorldToScreenPoint(null, image.transform.TransformPoint(vertices[k]));
                Vector2 a = fromTexture ? uv[i] : screenI, b = fromTexture ? uv[j] : screenJ, c = fromTexture ? uv[k] : screenK;
                Vector2 first = b - a, second = c - a, offset = point - a;
                float determinant = first.x * second.y - second.x * first.y;
                if (Mathf.Abs(determinant) < .000001f) continue;
                float u = (offset.x * second.y - second.x * offset.y) / determinant;
                float v = (first.x * offset.y - offset.x * first.y) / determinant;
                if (u < -.002f || v < -.002f || u + v > 1.002f) continue;
                mapped = fromTexture ? screenI * (1f - u - v) + screenJ * u + screenK * v
                    : uv[i] * (1f - u - v) + uv[j] * u + uv[k] * v;
                return true;
            }
            return false;
        }

        private static EquipmentItemView Find(BattleView view, EquipmentInstance item)
        {
            foreach (EquipmentItemView candidate in view.GetComponentsInChildren<EquipmentItemView>())
                if (ReferenceEquals(candidate.Item, item)) return candidate;
            throw new InvalidOperationException("Book fixture has no view for " + item.Definition.displayName);
        }

        private static Vector2 CardPoint(BattleView view, BattleUnitState actor)
        {
            foreach (CharacterCardView card in view.GetComponentsInChildren<CharacterCardView>())
                if (ReferenceEquals(card.Unit, actor)) return CardFormationChecks.ClickablePoint(card);
            throw new InvalidOperationException("Book fixture has no actor card.");
        }

        private static string Resources(BattleController battle)
        {
            var result = new StringBuilder().Append(battle.ActionPoints).Append('|').Append(battle.WheelUsed);
            foreach (BattleUnitState unit in battle.Allies)
            {
                result.Append('|').Append(unit.CurrentHealth).Append('/').Append(unit.MaxHealth).Append('/').Append(unit.CurrentArmor)
                    .Append('/').Append(unit.IsRotated).Append('/').Append(unit.IsBack).Append('/').Append(unit.HasUsedStandby)
                    .Append('/').Append(unit.HasUsedRotation).Append('/').Append(unit.HasUsedFlip).Append('/').Append(unit.HealingChargesRemaining);
                foreach (InventoryGridState grid in unit.EquipmentGrids) AppendItems(result, grid);
            }
            AppendItems(result, battle.Backpack);
            return result.ToString();
        }

        private static void AppendItems(StringBuilder result, InventoryGridState grid)
        {
            result.Append('[').Append(grid.Name);
            foreach (InventoryPlacement item in grid.Placements) result.Append('|').Append(item.Item.Id).Append(':').Append(item.X).Append(',').Append(item.Y);
            result.Append(']');
        }

        private static bool Inside(Vector2[] quad, Vector2 point)
        {
            bool positive = false, negative = false;
            for (int index = 0; index < quad.Length; index++)
            {
                Vector2 edge = quad[(index + 1) % quad.Length] - quad[index];
                Vector2 offset = point - quad[index];
                float cross = edge.x * offset.y - edge.y * offset.x;
                positive |= cross > .0001f; negative |= cross < -.0001f;
            }
            return !positive || !negative;
        }

        private static IEnumerator Move(Mouse mouse, Vector2 point)
        {
            InputSystem.QueueStateEvent(mouse, new MouseState { position = point });
            yield return null; yield return null;
        }

        private static IEnumerator Click(Mouse mouse, Vector2 point)
        {
            yield return Move(mouse, point);
            InputSystem.QueueStateEvent(mouse, new MouseState { position = point }.WithButton(MouseButton.Left));
            yield return null; yield return null;
            InputSystem.QueueStateEvent(mouse, new MouseState { position = point });
            yield return null; yield return null;
        }

        private static IEnumerator DoubleClick(Mouse mouse, Vector2 point)
        {
            yield return Move(mouse, point);
            for (int count = 0; count < 2; count++)
            {
                InputSystem.QueueStateEvent(mouse, new MouseState { position = point }.WithButton(MouseButton.Left));
                yield return null;
                InputSystem.QueueStateEvent(mouse, new MouseState { position = point });
                yield return null;
            }
            yield return null;
        }

        private static IEnumerator Capture(BattleView view, BattleVerificationReport report, string path, string name)
            => RunVerification.Capture(report, path, name, view.GetComponent<Canvas>());

        private static Vector2 Center(Transform transform)
        {
            RectTransform rect = (RectTransform)transform;
            return RectTransformUtility.WorldToScreenPoint(null, rect.TransformPoint(rect.rect.center));
        }

        private static T Read<T>(object owner, string name)
        {
            FieldInfo field = owner.GetType().GetField(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            Require(field != null, "Book fixture missing binding: " + name);
            return (T)field.GetValue(owner);
        }

        private static void Require(bool value, string message)
        {
            if (!value) throw new InvalidOperationException("Book UI polish: " + message);
        }
    }
}
#endif
