using System;
using System.Collections.Generic;
using System.Reflection;
using Godot;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Rooms;

namespace SpireVisorBridge;

// Non-destructively hides native DrawPile/DiscardPile/ExhaustPile/RelicInventory/MultiplayerContainer as well as
// the native Energy/Star/Fool/EndTurn/Ping widgets (replaced by our compact bottom bars in CombatDockView).
// Preserves IsVisibleInTree() via Modulate.A = 0 so CombatReader and native keyboard hotkeys (E/A/S/X) continue
// to work identically, and 100% restores visibility and mouse filters when leaving combat or hiding HUD.
internal sealed class CombatUiHider : IDisposable {
    private static readonly FieldInfo? EnergyCounterField =
        typeof(NCombatUi).GetField("_energyCounter", BindingFlags.Instance | BindingFlags.NonPublic);
    private static readonly FieldInfo? StarCounterField =
        typeof(NCombatUi).GetField("_starCounter", BindingFlags.Instance | BindingFlags.NonPublic);
    private static readonly FieldInfo? FoolCombatUiField =
        typeof(NCombatUi).GetField("_foolCombatUi", BindingFlags.Instance | BindingFlags.NonPublic);

    private readonly Dictionary<CanvasItem, Color> savedModulate = new();
    private readonly Dictionary<Control, Control.MouseFilterEnum> savedFilters = new();
    private readonly CombatHandLayout handLayout = new();
    private bool active;

    public void Sync(bool hide, bool hideMultiplayer, Rect2 handSlot) {
        if (!hide) {
            Restore();
            return;
        }
        active = true;
        var hideTargets = new List<CanvasItem>();
        if (NCombatRoom.Instance?.Ui is { } ui && GodotObject.IsInstanceValid(ui)) {
            if (ui.DrawPile is { } draw) hideTargets.Add(draw);
            if (ui.DiscardPile is { } discard) hideTargets.Add(discard);
            if (ui.ExhaustPile is { } exhaust) hideTargets.Add(exhaust);
            if (ui.EndTurnButton is { } endTurn) hideTargets.Add(endTurn);
            if (ui.PingButton is { } ping) hideTargets.Add(ping);
            if (ui.EnergyCounterContainer is { } energyContainer && GodotObject.IsInstanceValid(energyContainer))
                hideTargets.Add(energyContainer);
            if (EnergyCounterField?.GetValue(ui) is CanvasItem ec) hideTargets.Add(ec);
            if (StarCounterField?.GetValue(ui) is CanvasItem sc) hideTargets.Add(sc);
            if (FoolCombatUiField?.GetValue(ui) is CanvasItem fool) hideTargets.Add(fool);
        }
        handLayout.Sync(handSlot);
        if (NRun.Instance?.GlobalUi is { } global && GodotObject.IsInstanceValid(global)) {
            if (global.RelicInventory is { } relics) hideTargets.Add(relics);
            if (hideMultiplayer && global.MultiplayerPlayerContainer is { } party) hideTargets.Add(party);
        }
        foreach (var target in hideTargets) HideTree(target);
        if (!hideMultiplayer && NRun.Instance?.GlobalUi?.MultiplayerPlayerContainer is CanvasItem mp && savedModulate.ContainsKey(mp))
            RestoreSubtree(mp);
        PruneDead();
    }

    public void RefreshLayout(Rect2 handSlot) {
        if (!active) return;
        if (NCombatRoom.Instance?.Ui is { } ui && GodotObject.IsInstanceValid(ui)) {
            // Re-enforce alpha=0 in case STS2's AnimIn / OnTurnStarted / RefreshVisibility fades native controls back to 1.
            if (ui.EndTurnButton is { } endTurn) HideTree(endTurn);
            if (ui.PingButton is { } ping) HideTree(ping);
            if (EnergyCounterField?.GetValue(ui) is CanvasItem ec) HideTree(ec);
            if (StarCounterField?.GetValue(ui) is CanvasItem sc) HideTree(sc);
            if (FoolCombatUiField?.GetValue(ui) is CanvasItem fool) HideTree(fool);
        }
        handLayout.Sync(handSlot);
    }

    private void HideTree(CanvasItem root) {
        if (!GodotObject.IsInstanceValid(root) || !root.IsInsideTree()) return;
        if (!savedModulate.ContainsKey(root)) {
            var current = root.Modulate;
            savedModulate[root] = current.A > 0.01f ? current : new Color(current.R, current.G, current.B, 1f);
        }
        if (root.Modulate.A > 0.001f) {
            var c = root.Modulate;
            root.Modulate = new Color(c.R, c.G, c.B, 0f);
        }
        IgnoreMouseRecursive(root);
    }

    private void IgnoreMouseRecursive(Node node) {
        if (!GodotObject.IsInstanceValid(node)) return;
        if (node is Control ctrl) {
            if (!savedFilters.ContainsKey(ctrl)) savedFilters[ctrl] = ctrl.MouseFilter;
            if (ctrl.MouseFilter != Control.MouseFilterEnum.Ignore) ctrl.MouseFilter = Control.MouseFilterEnum.Ignore;
        }
        int count = node.GetChildCount();
        for (int i = 0; i < count; i++) IgnoreMouseRecursive(node.GetChild(i));
    }

    private void RestoreSubtree(CanvasItem root) {
        if (savedModulate.Remove(root, out var orig) && GodotObject.IsInstanceValid(root))
            root.Modulate = orig;
        RestoreMouseRecursive(root);
    }

    private void RestoreMouseRecursive(Node node) {
        if (!GodotObject.IsInstanceValid(node)) return;
        if (node is Control ctrl && savedFilters.Remove(ctrl, out var filter))
            ctrl.MouseFilter = filter;
        int count = node.GetChildCount();
        for (int i = 0; i < count; i++) RestoreMouseRecursive(node.GetChild(i));
    }

    public void Restore() {
        handLayout.Restore();
        if (!active && savedModulate.Count == 0 && savedFilters.Count == 0) return;
        active = false;
        foreach (var (item, orig) in savedModulate)
            if (GodotObject.IsInstanceValid(item)) item.Modulate = orig;
        foreach (var (ctrl, filter) in savedFilters)
            if (GodotObject.IsInstanceValid(ctrl)) ctrl.MouseFilter = filter;
        savedModulate.Clear();
        savedFilters.Clear();
    }

    private void PruneDead() {
        var deadItems = new List<CanvasItem>();
        foreach (var item in savedModulate.Keys)
            if (!GodotObject.IsInstanceValid(item)) deadItems.Add(item);
        foreach (var item in deadItems) savedModulate.Remove(item);
        var deadControls = new List<Control>();
        foreach (var ctrl in savedFilters.Keys)
            if (!GodotObject.IsInstanceValid(ctrl)) deadControls.Add(ctrl);
        foreach (var ctrl in deadControls) savedFilters.Remove(ctrl);
    }

    public void Dispose() => Restore();
}
