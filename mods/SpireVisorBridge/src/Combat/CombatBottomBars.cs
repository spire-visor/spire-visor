using System;
using System.Collections.Generic;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Rooms;

namespace SpireVisorBridge;

// Compact custom bottom-left Energy & Character Resource bar (50px total height; ~36px bar body + 50px octagonal socket).
// Draws the character's energy orb BEHIND the punched octagonal bezel of combat_energy_bar.png so the gem fills
// 100% of the socket edge-to-edge with zero dark gap, while displaying numeric Energy, diamond pips, and
// Regent Stars cleanly in one row. (Fool's Arrows & Melody live in FoolResourceStrip right above this bar.)
internal sealed class CompactEnergyBar {
    public const float BarHeight = 50f;
    private const float BarTexW = 512f;
    private const float BarTexH = 112f;
    private const float LeftCapSrc = 120f;
    private const float RightCapSrc = 26f;
    private const float SocketCenterXSrc = 55.8f;
    private const float SocketCenterYSrc = 55.6f;
    private const float OrbDiameterSrc = 98f;
    private const float SocketClipRadiusSrc = 47.2f;
    private const float BezelInnerTopBottomXSrc = 97f;
    private const float BezelInnerMidXSrc = 110f;
    private const float BodyInnerPadYSrc = 24f;

    public readonly Control Root = new() {
        CustomMinimumSize = new Vector2(180f, BarHeight),
        SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
        MouseFilter = Control.MouseFilterEnum.Stop
    };

    private readonly InfoHoverTooltip tooltip;
    private readonly Func<float> getDockRightX;

    private string characterId = "";
    private int energy;
    private int maxEnergy = 3;
    private int stars;
    private bool showStars;
    private bool ko;
    private int fontSize = 14;
    private bool hovered;

    public CompactEnergyBar(InfoHoverTooltip infoTooltip, Func<float> dockRightXProvider) {
        tooltip = infoTooltip;
        getDockRightX = dockRightXProvider;

        Root.Draw += DrawBar;
        Root.MouseEntered += () => {
            hovered = true;
            Root.QueueRedraw();
            ShowHoverTip();
        };
        Root.MouseExited += () => {
            hovered = false;
            Root.QueueRedraw();
            tooltip.Hide(this);
        };
    }

    public void SetFontSize(int size) {
        if (fontSize == size) return;
        fontSize = size;
        Root.QueueRedraw();
    }

    public void Sync(Player? player, bool korean) {
        string nextChar = "";
        int nextEnergy = 0, nextMax = 3, nextStars = 0;
        bool nextShowStars = false;

        if (player != null) {
            try { nextChar = player.Character?.Id.Entry ?? ""; } catch (Exception) { }
            if (player.PlayerCombatState is { } pcs) {
                nextEnergy = pcs.Energy;
                nextMax = Math.Max(0, pcs.MaxEnergy);
                nextStars = Math.Max(0, pcs.Stars);
                try { nextShowStars = player.Character?.ShouldAlwaysShowStarCounter == true || nextStars > 0; }
                catch (Exception) { nextShowStars = nextStars > 0; }
            }
        }

        bool changed = characterId != nextChar
            || energy != nextEnergy
            || maxEnergy != nextMax
            || stars != nextStars
            || showStars != nextShowStars
            || ko != korean;

        characterId = nextChar;
        energy = nextEnergy;
        maxEnergy = nextMax;
        stars = nextStars;
        showStars = nextShowStars;
        ko = korean;

        if (changed) {
            Root.QueueRedraw();
            if (hovered) ShowHoverTip();
        }
    }

    private void ShowHoverTip() {
        string title = ko ? $"에너지  {energy}/{maxEnergy}" : $"Energy  {energy}/{maxEnergy}";
        string body = ko
            ? "카드를 사용하는 데 필요한 자원입니다. 매 턴 시작 시 최대치로 회복됩니다."
            : "Current energy used to play cards. Refills to maximum at the start of each turn.";
        if (showStars) {
            body += ko
                ? $"\n\n★ 별: {stars} (일부 카드의 별 비용에 사용되며 턴이 끝나도 유지됩니다.)"
                : $"\n\n★ Stars: {stars} (Used for Star-cost cards and persists between turns.)";
        }
        tooltip.Show(this, HudSkins.CombatOrbTex(characterId), title, $"{energy}/{maxEnergy}", body, CharacterAccent(characterId), Root,
            rightOfDock: true, dockRightX: getDockRightX());
    }

    private void DrawBar() {
        var s = Root.Size;
        if (s.X < 60f || s.Y < 24f) return;

        float scale = s.Y / BarTexH;
        float leftScaleX = Math.Min(scale, (s.X * 0.45f) / LeftCapSrc);
        float rightCapW = Math.Min(RightCapSrc * scale, s.X * 0.45f);
        var socketCenter = new Vector2(SocketCenterXSrc * leftScaleX, SocketCenterYSrc * scale);
        float clipRx = SocketClipRadiusSrc * leftScaleX;
        float clipRy = SocketClipRadiusSrc * scale;
        bool depleted = energy <= 0;
        Color accent = CharacterAccent(characterId);

        // 1. Dark octagonal backing behind the socket so transparent icon edges never leak bright terrain
        DrawOctagonBacking(socketCenter, clipRx, clipRy, new Color("#0c141af2"));

        // 2. Character energy orb clipped to the socket octagon BEHIND the punched bronze bezel
        //    so it fills 100% edge-to-edge with zero gap and never leaks outside the bezel's diagonal rims
        if (HudIcons.Safe(HudSkins.CombatOrbTex(characterId)) is { } orbTex) {
            Color orbMod = depleted
                ? new Color(0.58f, 0.58f, 0.64f, 0.88f)
                : hovered ? new Color(1.08f, 1.08f, 1.08f, 1f) : Colors.White;
            DrawOctagonOrb(orbTex, socketCenter, clipRx, clipRy, orbMod);
        }

        // 3. Hand-painted 3-slice Energy Bar frame ON TOP of the orb rim
        var barTex = HudIcons.Safe(HudSkins.CombatEnergyBarTex);
        if (barTex != null) {
            Color frameMod = depleted
                ? new Color(0.76f, 0.78f, 0.82f, 0.96f)
                : hovered ? new Color(1.08f, 1.06f, 1.02f, 1f) : Colors.White;
            HudSkins.DrawHorizontal3Slice(Root, barTex, new Rect2(Vector2.Zero, s), LeftCapSrc, RightCapSrc, frameMod);
        } else {
            Root.DrawRect(new Rect2(0f, s.Y * 0.14f, s.X, s.Y * 0.72f), HudStyle.StsTealDeep);
            Root.DrawRect(new Rect2(0.5f, s.Y * 0.14f + 0.5f, s.X - 1f, s.Y * 0.72f - 1f), HudStyle.StsRim, false, 1.5f);
        }

        // 4. Subtle character-tinted inner sheen conforming to the right octagonal bezel edge and flat stone interior
        float midY = s.Y * 0.5f;
        float bodyTop = BodyInnerPadYSrc * scale;
        float bodyBottom = s.Y - BodyInnerPadYSrc * scale;
        float bodyRight = s.X - Math.Max(8f, rightCapW * 0.72f);
        float leftEdgeX = barTex != null ? BezelInnerTopBottomXSrc * leftScaleX : 1.5f;
        float leftPeakX = barTex != null ? BezelInnerMidXSrc * leftScaleX : 1.5f;
        if (!depleted && bodyRight > leftPeakX + 20f) {
            float fadeEnd = leftPeakX + (bodyRight - leftPeakX) * 0.62f;
            var tintMid = new Color(accent.R, accent.G, accent.B, 0.22f);
            var tintEdge = new Color(accent.R, accent.G, accent.B, 0.08f);
            var tintEnd = new Color(accent.R, accent.G, accent.B, 0f);
            Root.DrawPolygon(
                new[] { new Vector2(leftEdgeX, bodyTop), new Vector2(fadeEnd, bodyTop), new Vector2(fadeEnd, midY), new Vector2(leftPeakX, midY) },
                new[] { tintEdge, tintEnd, tintEnd, tintMid });
            Root.DrawPolygon(
                new[] { new Vector2(leftPeakX, midY), new Vector2(fadeEnd, midY), new Vector2(fadeEnd, bodyBottom), new Vector2(leftEdgeX, bodyBottom) },
                new[] { tintMid, tintEnd, tintEnd, tintEdge });
        }

        // 5. Numeric energy readout: bold current / max
        float curX = leftPeakX + 8f;
        int curPx = Math.Clamp(fontSize + 6, 17, 24);
        int maxPx = Math.Clamp(fontSize, 12, 18);
        string curStr = energy.ToString();
        string sepStr = "/";
        string maxStr = maxEnergy.ToString();

        Color curCol = depleted ? HudStyle.Danger
            : energy > maxEnergy ? HudStyle.Positive.Lightened(.12f)
            : HudStyle.StsCream;

        float curAscent = HudStyle.Bold.GetAscent(curPx);
        float curLineH = HudStyle.Bold.GetHeight(curPx);
        float baseY = midY + (curAscent - curLineH * 0.5f) - 1f;
        var curDim = HudStyle.Bold.GetStringSize(curStr, HorizontalAlignment.Left, -1, curPx);
        DrawShadowText(HudStyle.Bold, new Vector2(curX, baseY), curStr, curPx, curCol);
        curX += curDim.X + 2f;

        var sepDim = HudStyle.Bold.GetStringSize(sepStr, HorizontalAlignment.Left, -1, maxPx);
        DrawShadowText(HudStyle.Bold, new Vector2(curX, baseY - 1.5f), sepStr, maxPx, HudStyle.Muted);
        curX += sepDim.X + 1.5f;

        var maxDim = HudStyle.Bold.GetStringSize(maxStr, HorizontalAlignment.Left, -1, maxPx);
        DrawShadowText(HudStyle.Bold, new Vector2(curX, baseY - 1.5f), maxStr, maxPx, HudStyle.Ink.Darkened(.12f));
        curX += maxDim.X + 8f;

        // 6. Right-side slot: Regent Stars OR subtle localized label
        float rightReservedX = bodyRight - 4f;
        if (showStars) {
            string starTxt = stars.ToString();
            int starPx = Math.Clamp(fontSize + 1, 13, 18);
            var starDim = HudStyle.Bold.GetStringSize(starTxt, HorizontalAlignment.Left, -1, starPx);
            float iconSize = 17f;
            float pillW = iconSize + starDim.X + 14f;
            float pillH = Math.Min(24f, bodyBottom - bodyTop - 2f);
            float pillX = rightReservedX - pillW;
            float pillY = midY - pillH * 0.5f;
            var pillRect = new Rect2(pillX, pillY, pillW, pillH);
            Root.DrawRect(pillRect, new Color("#0c141ac8"));
            Root.DrawRect(pillRect, new Color(HudStyle.Star.R, HudStyle.Star.G, HudStyle.Star.B, 0.55f), false, 1.2f);
            if (HudIcons.Safe(HudSkins.CombatStarTex) is { } starTex) {
                Root.DrawTextureRect(starTex, new Rect2(pillX + 4f, midY - iconSize * 0.5f, iconSize, iconSize), false, Colors.White);
            }
            float sBaseY = midY + (HudStyle.Bold.GetAscent(starPx) - HudStyle.Bold.GetHeight(starPx) * 0.5f);
            DrawShadowText(HudStyle.Bold, new Vector2(pillX + iconSize + 7f, sBaseY), starTxt, starPx, HudStyle.Star.Lightened(.18f));
            rightReservedX = pillX - 8f;
        } else {
            string tag = depleted ? (ko ? "소진" : "Empty") : (ko ? "에너지" : "Energy");
            int tagPx = Math.Clamp(fontSize - 3, 10, 13);
            var tagDim = HudStyle.Regular.GetStringSize(tag, HorizontalAlignment.Left, -1, tagPx);
            float tagX = rightReservedX - tagDim.X - 2f;
            if (tagX > curX + 10f) {
                float tBaseY = midY + (HudStyle.Regular.GetAscent(tagPx) - HudStyle.Regular.GetHeight(tagPx) * 0.5f) - 0.5f;
                DrawShadowText(HudStyle.Regular, new Vector2(tagX, tBaseY), tag, tagPx,
                    depleted ? HudStyle.Danger.Darkened(.12f) : HudStyle.Muted.Darkened(.08f));
                rightReservedX = tagX - 8f;
            }
        }

        // 7. Diamond energy pips in the remaining space between the readout and right-side badge
        int totalPips = Math.Min(Math.Max(energy, maxEnergy), 6);
        float pipStep = 11f;
        float pipRadius = 3.8f;
        if (totalPips > 0 && curX + totalPips * pipStep <= rightReservedX) {
            for (int i = 0; i < totalPips; i++) {
                bool lit = i < energy;
                var center = new Vector2(curX + i * pipStep + pipRadius, midY);
                var pts = new[] {
                    center + new Vector2(0f, -pipRadius),
                    center + new Vector2(pipRadius, 0f),
                    center + new Vector2(0f, pipRadius),
                    center + new Vector2(-pipRadius, 0f)
                };
                Root.DrawColoredPolygon(pts, lit ? accent.Lightened(.12f) : new Color("#0a1116b8"));
                var closed = new[] { pts[0], pts[1], pts[2], pts[3], pts[0] };
                Root.DrawPolyline(closed, lit
                    ? new Color(HudStyle.StsCream.R, HudStyle.StsCream.G, HudStyle.StsCream.B, 0.72f)
                    : new Color(HudStyle.Muted.R, HudStyle.Muted.G, HudStyle.Muted.B, 0.34f), 1f, true);
            }
        }
    }

    private void DrawOctagonBacking(Vector2 center, float rx, float ry, Color color) {
        var pts = new Vector2[8];
        for (int i = 0; i < 8; i++) {
            float angle = i * (Mathf.Pi / 4f);
            pts[i] = center + new Vector2(MathF.Cos(angle) * rx, MathF.Sin(angle) * ry);
        }
        Root.DrawColoredPolygon(pts, color);
    }

    private void DrawOctagonOrb(Texture2D tex, Vector2 center, float rx, float ry, Color modulate) {
        const float uvRadius = SocketClipRadiusSrc / OrbDiameterSrc;
        var pts = new Vector2[8];
        var uvs = new Vector2[8];
        var cols = new Color[8];
        for (int i = 0; i < 8; i++) {
            float angle = i * (Mathf.Pi / 4f);
            float cos = MathF.Cos(angle);
            float sin = MathF.Sin(angle);
            pts[i] = center + new Vector2(cos * rx, sin * ry);
            uvs[i] = new Vector2(0.5f + cos * uvRadius, 0.5f + sin * uvRadius);
            cols[i] = modulate;
        }
        Root.DrawPolygon(pts, cols, uvs, tex);
    }

    private void DrawShadowText(Font font, Vector2 pos, string text, int px, Color color) {
        Root.DrawString(font, pos + new Vector2(1.2f, 1.4f), text, HorizontalAlignment.Left, -1, px, new Color(0f, 0f, 0f, 0.85f));
        Root.DrawString(font, pos, text, HorizontalAlignment.Left, -1, px, color);
    }

    private static string NormalizeChar(string? raw) {
        if (string.IsNullOrWhiteSpace(raw)) return "";
        string lo = raw.Trim().ToLowerInvariant();
        int dot = lo.LastIndexOf('.');
        return dot >= 0 ? lo[(dot + 1)..] : lo;
    }

    private static Color CharacterAccent(string? id) => NormalizeChar(id) switch {
        "ironclad" or "the_ironclad" or "warrior" => new Color("#e86c42"),
        "silent" or "the_silent" => new Color("#5cd48a"),
        "defect" or "the_defect" or "robot" => new Color("#56b8f2"),
        "necrobinder" or "the_necrobinder" or "necro" => new Color("#b57ee8"),
        "regent" or "the_regent" => new Color("#f2c85b"),
        "fool" or "the_fool" => new Color("#c794f2"),
        _ => HudStyle.Gold
    };
}

// Hand-painted Fool Quiver (Arrows) & Melody (Wah/Cho/Ki) resource tray attached directly above CompactEnergyBar.
// Replaces the hidden native NFoolCombatUi without overlapping the Draw Pile dock, and stays visible for any
// character who is the Fool or holds Fool arrows/melodies mid-combat (matching NFoolCombatUi.RefreshVisibility).
internal sealed class FoolResourceStrip {
    public const float TrayHeight = 36f;
    private const float CapSrcPx = 22f;

    public readonly Control Root = new() {
        CustomMinimumSize = new Vector2(180f, TrayHeight),
        SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
        MouseFilter = Control.MouseFilterEnum.Stop,
        Visible = false
    };

    private readonly InfoHoverTooltip tooltip;
    private readonly Func<float> getDockRightX;

    private bool[] arrowReady = Array.Empty<bool>();
    private int arrowsAvailable;
    private int arrowsTotal;
    private bool playedWah, playedCho, playedKi;
    private bool ko;
    private int fontSize = 14;
    private bool hovered;

    public bool Visible => GodotObject.IsInstanceValid(Root) && Root.Visible;

    public FoolResourceStrip(InfoHoverTooltip infoTooltip, Func<float> dockRightXProvider) {
        tooltip = infoTooltip;
        getDockRightX = dockRightXProvider;

        Root.Draw += DrawTray;
        Root.MouseEntered += () => {
            hovered = true;
            Root.QueueRedraw();
            ShowHoverTip();
        };
        Root.MouseExited += () => {
            hovered = false;
            Root.QueueRedraw();
            tooltip.Hide(this);
        };
    }

    public void SetFontSize(int size) {
        if (fontSize == size) return;
        fontSize = size;
        Root.QueueRedraw();
    }

    /// <summary>Updates arrow slots and melody states. Returns true if tray visibility changed.</summary>
    public bool Sync(Player? player, bool korean) {
        bool nextIsFool = false;
        int nextAvail = 0, nextTotal = 0;
        bool[] nextSlots = Array.Empty<bool>();
        bool nextWah = false, nextCho = false, nextKi = false;

        if (player != null) {
            try {
                string raw = player.Character?.Id.Entry ?? "";
                string lo = raw.Trim().ToLowerInvariant();
                int dot = lo.LastIndexOf('.');
                if (dot >= 0) lo = lo[(dot + 1)..];
                nextIsFool = lo is "fool" or "the_fool";
            } catch (Exception) { }

            if (player.PlayerCombatState is { } pcs) {
                try {
                    var arrows = pcs.Arrows;
                    nextTotal = arrows.Count;
                    nextAvail = pcs.AvailableArrowCount;
                    if (nextTotal > 0) {
                        nextSlots = new bool[nextTotal];
                        for (int i = 0; i < nextTotal; i++) {
                            bool avail = false;
                            try { avail = arrows[i].IsAvailable; } catch (Exception) { }
                            nextSlots[i] = avail;
                        }
                    }
                } catch (Exception) { }
            }

            try {
                nextWah = MelodyCmd.HasMelody(player, CardTag.Wah);
                nextCho = MelodyCmd.HasMelody(player, CardTag.Cho);
                nextKi = MelodyCmd.HasMelody(player, CardTag.Ki);
            } catch (Exception) { }
        }

        bool nextVisible = nextIsFool || nextTotal > 0 || nextWah || nextCho || nextKi;
        bool visChanged = Root.Visible != nextVisible;
        if (visChanged) {
            Root.Visible = nextVisible;
            if (!nextVisible && hovered) {
                hovered = false;
                tooltip.Hide(this);
            }
        }

        bool slotsChanged = arrowReady.Length != nextSlots.Length;
        if (!slotsChanged) {
            for (int i = 0; i < nextSlots.Length; i++) {
                if (arrowReady[i] != nextSlots[i]) { slotsChanged = true; break; }
            }
        }

        bool changed = visChanged
            || slotsChanged
            || arrowsAvailable != nextAvail
            || arrowsTotal != nextTotal
            || playedWah != nextWah
            || playedCho != nextCho
            || playedKi != nextKi
            || ko != korean;

        arrowReady = nextSlots;
        arrowsAvailable = nextAvail;
        arrowsTotal = nextTotal;
        playedWah = nextWah;
        playedCho = nextCho;
        playedKi = nextKi;
        ko = korean;

        if (changed && nextVisible) {
            Root.QueueRedraw();
            if (hovered) ShowHoverTip();
        }
        return visChanged;
    }

    private void ShowHoverTip() {
        string title = ko
            ? $"화살  {arrowsAvailable}/{arrowsTotal}  ·  멜로디"
            : $"Arrows  {arrowsAvailable}/{arrowsTotal}  ·  Melody";
        string arrowLine = arrowsTotal > 0
            ? (ko
                ? $"사용 가능한 화살: {arrowsAvailable}개 / 전체 슬롯: {arrowsTotal}개\n발사한 화살은 회수 전까지 비어 있는 슬롯으로 표시됩니다."
                : $"Available arrows: {arrowsAvailable} / Total slots: {arrowsTotal}\nShot arrows appear dimmed until retrieved.")
            : (ko ? "현재 보유 중인 화살 슬롯이 없습니다." : "No arrow slots currently held.");

        string activeMelodies = string.Join(" · ", BuildActiveMelodyNames());
        string melodyLine = ko
            ? $"활성 멜로디: {(activeMelodies.Length > 0 ? activeMelodies : "없음")}"
            : $"Active Melodies: {(activeMelodies.Length > 0 ? activeMelodies : "None")}";

        tooltip.Show(this, HudSkins.FoolArrowReadyTex, title, $"{arrowsAvailable}/{arrowsTotal}",
            arrowLine + "\n\n" + melodyLine, new Color("#c794f2"), Root,
            rightOfDock: true, dockRightX: getDockRightX());
    }

    private List<string> BuildActiveMelodyNames() {
        var list = new List<string>(3);
        if (playedWah) list.Add(ko ? "와 (Wah)" : "Wah");
        if (playedCho) list.Add(ko ? "초 (Cho)" : "Cho");
        if (playedKi) list.Add(ko ? "키 (Ki)" : "Ki");
        return list;
    }

    private void DrawTray() {
        var s = Root.Size;
        if (s.X < 80f || s.Y < 20f) return;

        var trayTex = HudIcons.Safe(HudSkins.CombatFoolTrayTex);
        if (trayTex != null) {
            Color mod = hovered ? new Color(1.08f, 1.06f, 1.02f, 1f) : Colors.White;
            HudSkins.DrawHorizontal3Slice(Root, trayTex, new Rect2(Vector2.Zero, s), CapSrcPx, CapSrcPx, mod);
        } else {
            Root.DrawRect(new Rect2(Vector2.Zero, s), HudStyle.StsTealDeep);
            Root.DrawRect(new Rect2(0.5f, 0.5f, s.X - 1f, s.Y - 1f), HudStyle.StsRim, false, 1.5f);
        }

        float midY = s.Y * 0.5f;
        const float padX = 11f;

        // 1. Right section: 3 hand-painted Melody Medallions (와 / 초 / 키)
        float medSize = Math.Clamp(s.Y - 11f, 20f, 25f);
        float medGap = 3.5f;
        float medStep = medSize + medGap;
        float melodyGroupW = medSize * 3f + medGap * 2f;
        float melodyStartX = s.X - padX - melodyGroupW;

        Texture2D?[] medTex = {
            HudIcons.Safe(HudSkins.FoolMelodyWahTex),
            HudIcons.Safe(HudSkins.FoolMelodyChoTex),
            HudIcons.Safe(HudSkins.FoolMelodyKiTex)
        };
        bool[] active = { playedWah, playedCho, playedKi };
        string[] labels = ko ? new[] { "와", "초", "키" } : new[] { "W", "C", "K" };
        Color[] fallbackCols = { HudStyle.Attack, HudStyle.Skill, HudStyle.Positive };
        int letterPx = Math.Clamp(fontSize - 3, 10, 13);
        float letterBaseY = midY + (HudStyle.Bold.GetAscent(letterPx) - HudStyle.Bold.GetHeight(letterPx) * 0.5f) - 0.5f;

        for (int i = 0; i < 3; i++) {
            float mx = melodyStartX + i * medStep;
            var rect = new Rect2(mx, midY - medSize * 0.5f, medSize, medSize);
            if (medTex[i] is { } tex) {
                Color mod = active[i]
                    ? Colors.White
                    : new Color(0.32f, 0.36f, 0.40f, 0.72f);
                Root.DrawTextureRect(tex, rect, false, mod);
            } else {
                var c = rect.GetCenter();
                float r = medSize * 0.48f;
                Root.DrawCircle(c, r, active[i] ? fallbackCols[i].Darkened(.15f) : new Color("#0c141ac8"));
                Root.DrawArc(c, r, 0, Mathf.Tau, 18, active[i] ? HudStyle.Gold : HudStyle.StsRim, 1.3f, true);
            }
            var ld = HudStyle.Bold.GetStringSize(labels[i], HorizontalAlignment.Left, -1, letterPx);
            float tx = mx + (medSize - ld.X) * 0.5f;
            Color ink = active[i] ? HudStyle.StsCream : new Color(0.62f, 0.67f, 0.71f, 0.62f);
            DrawShadowText(HudStyle.Bold, new Vector2(tx, letterBaseY), labels[i], letterPx, ink);
        }

        // 2. Subtle antique-bronze vertical divider
        float dividerX = melodyStartX - 8f;
        if (dividerX > padX + 40f) {
            Root.DrawLine(
                new Vector2(dividerX, 7f),
                new Vector2(dividerX, s.Y - 7f),
                new Color(HudStyle.Gold.R, HudStyle.Gold.G, HudStyle.Gold.B, 0.42f), 1.4f, true);
        }

        // 3. Left section: Quiver arrows (ready/away icons + crisp "avail/total" counter)
        float arrowAreaLeft = padX;
        float arrowAreaRight = dividerX - 8f;
        float arrowAreaW = arrowAreaRight - arrowAreaLeft;
        if (arrowAreaW < 28f) return;

        string countTxt = $"{arrowsAvailable}/{arrowsTotal}";
        int countPx = Math.Clamp(fontSize, 12, 16);
        var countDim = HudStyle.Bold.GetStringSize(countTxt, HorizontalAlignment.Left, -1, countPx);
        float countX = arrowAreaRight - countDim.X;
        float countBaseY = midY + (HudStyle.Bold.GetAscent(countPx) - HudStyle.Bold.GetHeight(countPx) * 0.5f) - 0.5f;
        Color countCol = arrowsTotal == 0 ? HudStyle.Muted
            : arrowsAvailable == 0 ? HudStyle.Danger.Lightened(.12f)
            : HudStyle.StsCream;
        DrawShadowText(HudStyle.Bold, new Vector2(countX, countBaseY), countTxt, countPx, countCol);

        var readyTex = HudIcons.Safe(HudSkins.FoolArrowReadyTex);
        var awayTex = HudIcons.Safe(HudSkins.FoolArrowAwayTex);
        float iconsAvailW = countX - arrowAreaLeft - 6f;
        float iconSize = Math.Clamp(s.Y - 12f, 18f, 23f);

        if (iconsAvailW >= iconSize) {
            if (arrowsTotal == 0) {
                if (awayTex != null) {
                    Root.DrawTextureRect(awayTex, new Rect2(arrowAreaLeft, midY - iconSize * 0.5f, iconSize, iconSize), false,
                        new Color(0.72f, 0.76f, 0.80f, 0.60f));
                }
            } else {
                float step = iconSize - 2f;
                int maxIcons = Math.Max(1, (int)((iconsAvailW - iconSize) / step) + 1);
                if (arrowsTotal <= maxIcons) {
                    for (int i = 0; i < arrowsTotal; i++) {
                        bool isReady = i < arrowReady.Length && arrowReady[i];
                        var tex = isReady ? readyTex : awayTex;
                        var r = new Rect2(arrowAreaLeft + i * step, midY - iconSize * 0.5f, iconSize, iconSize);
                        if (tex != null) {
                            Root.DrawTextureRect(tex, r, false, isReady ? Colors.White : new Color(0.78f, 0.82f, 0.86f, 0.80f));
                        }
                    }
                } else {
                    // Compact overflow mode when holding 6+ arrow slots: show ready icon + away icon hint cleanly
                    var leadTex = arrowsAvailable > 0 ? readyTex : awayTex;
                    if (leadTex != null) {
                        Root.DrawTextureRect(leadTex, new Rect2(arrowAreaLeft, midY - iconSize * 0.5f, iconSize, iconSize), false,
                            arrowsAvailable > 0 ? Colors.White : new Color(0.75f, 0.79f, 0.83f, 0.78f));
                    }
                    if (arrowsTotal > arrowsAvailable && awayTex != null && iconsAvailW >= iconSize + step) {
                        Root.DrawTextureRect(awayTex, new Rect2(arrowAreaLeft + step, midY - iconSize * 0.5f, iconSize, iconSize), false,
                            new Color(0.72f, 0.76f, 0.80f, 0.65f));
                    }
                }
            }
        }
    }

    private void DrawShadowText(Font font, Vector2 pos, string text, int px, Color color) {
        Root.DrawString(font, pos + new Vector2(1.2f, 1.4f), text, HorizontalAlignment.Left, -1, px, new Color(0f, 0f, 0f, 0.88f));
        Root.DrawString(font, pos, text, HorizontalAlignment.Left, -1, px, color);
    }
}

// Hand-painted multiplayer End-Turn readiness ribbon attached directly above CompactEndTurnBar.
// Restores native NEndTurnButton._playerIconContainer visibility by showing every combat player's character
// portrait inside a beveled emerald (ready) or slate (acting) ring plus an explicit "완료 X/Y" count.
internal sealed class CoopEndTurnRibbon {
    public const float RibbonHeight = 32f;
    private const float CapSrcPx = 39f;
    private const ulong FlashDurationMs = 550;

    private readonly record struct SeatVote(ulong Id, string Name, Texture2D? Icon, bool Ready, bool IsSelf);

    public readonly Control Root = new() {
        CustomMinimumSize = new Vector2(180f, RibbonHeight),
        SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
        MouseFilter = Control.MouseFilterEnum.Stop,
        Visible = false
    };

    private readonly InfoHoverTooltip tooltip;
    private readonly List<SeatVote> seats = new();
    private readonly Dictionary<ulong, bool> lastReady = new();
    private readonly Dictionary<ulong, ulong> flashUntilMs = new();
    private bool ko;
    private int fontSize = 14;
    private bool hovered;

    public bool Visible => GodotObject.IsInstanceValid(Root) && Root.Visible;

    public CoopEndTurnRibbon(InfoHoverTooltip infoTooltip) {
        tooltip = infoTooltip;
        Root.Draw += DrawRibbon;
        Root.MouseEntered += () => {
            hovered = true;
            Root.QueueRedraw();
            ShowHoverTip();
        };
        Root.MouseExited += () => {
            hovered = false;
            Root.QueueRedraw();
            tooltip.Hide(this);
        };
    }

    public void SetFontSize(int size) {
        if (fontSize == size) return;
        fontSize = size;
        Root.QueueRedraw();
    }

    /// <summary>Updates all player ready votes. Returns true if ribbon visibility changed.</summary>
    public bool Sync(IReadOnlyList<InspectorPlayerSnapshot> allPlayers, bool korean) {
        bool nextVisible = allPlayers.Count > 1;
        bool visChanged = Root.Visible != nextVisible;
        if (visChanged) {
            Root.Visible = nextVisible;
            if (!nextVisible) {
                seats.Clear();
                lastReady.Clear();
                flashUntilMs.Clear();
                if (hovered) {
                    hovered = false;
                    tooltip.Hide(this);
                }
                return true;
            }
        }
        if (!nextVisible) return false;

        ulong now = Time.GetTicksMsec();
        bool changed = visChanged || ko != korean || seats.Count != allPlayers.Count;
        ko = korean;

        var nextSeats = new List<SeatVote>(allPlayers.Count);
        var activeIds = new HashSet<ulong>();
        for (int i = 0; i < allPlayers.Count; i++) {
            var p = allPlayers[i];
            activeIds.Add(p.Id);
            bool ready = p.Ready;
            if (p.Player != null && p.HasCombatState) {
                try { ready = CombatManager.Instance?.IsPlayerReadyToEndTurn(p.Player) == true; } catch (Exception) { }
            }
            if (lastReady.TryGetValue(p.Id, out bool prevReady) && !prevReady && ready)
                flashUntilMs[p.Id] = now + FlashDurationMs;
            lastReady[p.Id] = ready;

            var sv = new SeatVote(p.Id, p.Name, p.CharacterIcon, ready, p.IsSelf);
            if (!changed && i < seats.Count) {
                var old = seats[i];
                if (old.Id != sv.Id || old.Ready != sv.Ready || !ReferenceEquals(old.Icon, sv.Icon) || old.Name != sv.Name)
                    changed = true;
            }
            nextSeats.Add(sv);
        }

        seats.Clear();
        seats.AddRange(nextSeats);

        bool animating = false;
        foreach (var id in new List<ulong>(flashUntilMs.Keys)) {
            if (!activeIds.Contains(id) || now >= flashUntilMs[id])
                flashUntilMs.Remove(id);
            else
                animating = true;
        }
        foreach (var id in new List<ulong>(lastReady.Keys))
            if (!activeIds.Contains(id)) lastReady.Remove(id);

        if (changed || animating) {
            Root.QueueRedraw();
            if (changed && hovered) ShowHoverTip();
        }
        return visChanged;
    }

    /// <summary>Lightweight per-frame refresh for live players and active emerald pulse animations.</summary>
    public void RefreshLive(IReadOnlyList<Player>? livePlayers) {
        if (!Visible || seats.Count == 0) return;
        ulong now = Time.GetTicksMsec();
        bool changed = false;

        if (livePlayers != null && livePlayers.Count > 1) {
            for (int i = 0; i < seats.Count; i++) {
                var sv = seats[i];
                Player? match = null;
                for (int j = 0; j < livePlayers.Count; j++) {
                    if (livePlayers[j].NetId == sv.Id) { match = livePlayers[j]; break; }
                }
                if (match == null) continue;
                bool liveReady = sv.Ready;
                try { liveReady = CombatManager.Instance?.IsPlayerReadyToEndTurn(match) == true; } catch (Exception) { }
                if (liveReady != sv.Ready) {
                    if (!sv.Ready && liveReady) flashUntilMs[sv.Id] = now + FlashDurationMs;
                    lastReady[sv.Id] = liveReady;
                    seats[i] = sv with { Ready = liveReady };
                    changed = true;
                }
            }
        }

        bool animating = false;
        foreach (var id in new List<ulong>(flashUntilMs.Keys)) {
            if (now >= flashUntilMs[id]) { flashUntilMs.Remove(id); changed = true; }
            else animating = true;
        }
        if (changed || animating) {
            Root.QueueRedraw();
            if (changed && hovered) ShowHoverTip();
        }
    }

    private void ShowHoverTip() {
        int readyCount = 0;
        var lines = new List<string>(seats.Count);
        foreach (var s in seats) {
            if (s.Ready) readyCount++;
            string selfTag = s.IsSelf ? (ko ? " (나)" : " (You)") : "";
            string state = s.Ready
                ? (ko ? "✓ 턴 종료 완료" : "✓ Ended Turn")
                : (ko ? "· 행동 중" : "· Acting");
            lines.Add($"{s.Name}{selfTag}  —  {state}");
        }
        string title = ko ? $"턴 종료 현황  {readyCount}/{seats.Count}" : $"Turn Ready  {readyCount}/{seats.Count}";
        tooltip.Show(this, HudSkins.CoopReadyBadgeTex, title, $"{readyCount}/{seats.Count}",
            string.Join("\n", lines), readyCount > 0 ? HudStyle.Positive : HudStyle.StsRim, Root,
            rightOfDock: false);
    }

    private void DrawRibbon() {
        var s = Root.Size;
        if (s.X < 80f || s.Y < 18f || seats.Count == 0) return;

        int readyCount = 0;
        for (int i = 0; i < seats.Count; i++) if (seats[i].Ready) readyCount++;
        bool anyReady = readyCount > 0;
        bool allReady = readyCount == seats.Count;

        var ribTex = HudIcons.Safe(HudSkins.CoopReadyRibbonTex);
        if (ribTex != null) {
            Color mod = allReady
                ? new Color(0.92f, 1.12f, 1.00f, 0.99f)
                : hovered ? new Color(1.08f, 1.08f, 1.05f, 0.99f) : new Color(0.98f, 0.99f, 1.0f, 0.96f);
            HudSkins.DrawHorizontal3Slice(Root, ribTex, new Rect2(Vector2.Zero, s), CapSrcPx, CapSrcPx, mod);
        } else {
            Root.DrawRect(new Rect2(Vector2.Zero, s), HudStyle.StsTealDeep);
            Root.DrawRect(new Rect2(0.5f, 0.5f, s.X - 1f, s.Y - 1f), anyReady ? HudStyle.Positive : HudStyle.StsRim, false, 1.5f);
        }

        float midY = s.Y * 0.5f;
        float capPad = Math.Clamp(s.Y * 0.48f, 14f, 20f);

        // Right-aligned ready count ("완료 2/3" / "Ready 2/3")
        string countStr = ko ? $"완료 {readyCount}/{seats.Count}" : $"Ready {readyCount}/{seats.Count}";
        int px = Math.Clamp(fontSize - 1, 11, 15);
        var countDim = HudStyle.Bold.GetStringSize(countStr, HorizontalAlignment.Left, -1, px);
        float countX = s.X - capPad - countDim.X;
        float countBaseY = midY + (HudStyle.Bold.GetAscent(px) - HudStyle.Bold.GetHeight(px) * 0.5f) - 0.5f;
        Color countCol = allReady ? HudStyle.Positive.Lightened(.26f)
            : anyReady ? HudStyle.Positive.Lightened(.12f)
            : HudStyle.Muted;
        DrawShadowText(HudStyle.Bold, new Vector2(countX, countBaseY), countStr, px, countCol);

        // Left-aligned player vote rings (portrait inside beveled ring + emerald check badge when ready)
        float ringSize = Math.Clamp(s.Y - 6f, 22f, 26f);
        float availW = Math.Max(ringSize, countX - capPad - 8f);
        float gap = seats.Count > 1 ? Math.Min(6f, Math.Max(2f, (availW - ringSize * seats.Count) / (seats.Count - 1))) : 0f;
        float step = ringSize + gap;
        float startX = capPad;

        var readyRing = HudIcons.Safe(HudSkins.CoopVoteRingReadyTex);
        var waitRing = HudIcons.Safe(HudSkins.CoopVoteRingWaitTex);
        var badgeTex = HudIcons.Safe(HudSkins.CoopReadyBadgeTex);
        ulong now = Time.GetTicksMsec();

        for (int i = 0; i < seats.Count; i++) {
            var sv = seats[i];
            float rx = startX + i * step;
            if (rx + ringSize > countX - 4f) break;
            float ry = midY - ringSize * 0.5f;
            var center = new Vector2(rx + ringSize * 0.5f, midY);

            // Flash halo right when a teammate clicks End Turn
            float flashAlpha = 0f;
            if (flashUntilMs.TryGetValue(sv.Id, out ulong until) && now < until) {
                flashAlpha = (until - now) / (float)FlashDurationMs;
                float haloR = ringSize * (0.54f + (1f - flashAlpha) * 0.22f);
                Root.DrawCircle(center, haloR, new Color(0.28f, 0.94f, 0.64f, flashAlpha * 0.45f));
            }

            // Dark circular backing inside ring
            Root.DrawCircle(center, ringSize * 0.36f, new Color("#0c141af2"));

            // Character portrait inside hollow ring center
            if (HudIcons.Safe(sv.Icon) is { } icon) {
                float pSize = ringSize * 0.58f;
                Color pMod = sv.Ready ? Colors.White : new Color(0.68f, 0.72f, 0.76f, 0.72f);
                Root.DrawTextureRect(icon, new Rect2(center.X - pSize * 0.5f, center.Y - pSize * 0.5f, pSize, pSize), false, pMod);
            }

            // Metallic ring frame on top
            var ringTex = sv.Ready ? readyRing : waitRing;
            if (ringTex != null) {
                float boost = 1f + flashAlpha * 0.35f;
                Root.DrawTextureRect(ringTex, new Rect2(rx, ry, ringSize, ringSize), false, new Color(boost, boost, boost, 1f));
            } else {
                Root.DrawArc(center, ringSize * 0.45f, 0, Mathf.Tau, 20, sv.Ready ? HudStyle.Positive : HudStyle.StsRim, 2.2f, true);
            }

            // Crisp emerald checkmark seal at bottom-right when ready
            if (sv.Ready && badgeTex != null) {
                float bSize = Math.Clamp(ringSize * 0.48f, 11f, 13f);
                var bRect = new Rect2(rx + ringSize - bSize + 2f, ry + ringSize - bSize + 1.5f, bSize, bSize);
                Root.DrawTextureRect(badgeTex, bRect, false, Colors.White);
            }
        }
    }

    private void DrawShadowText(Font font, Vector2 pos, string text, int px, Color color) {
        Root.DrawString(font, pos + new Vector2(1.2f, 1.4f), text, HorizontalAlignment.Left, -1, px, new Color(0f, 0f, 0f, 0.85f));
        Root.DrawString(font, pos, text, HorizontalAlignment.Left, -1, px, color);
    }
}

// Compact custom bottom-right End Turn + Co-op Ping bar (50px slot height, 44px hex banner) that mirrors
// STS2's live NEndTurnButton and NPingButton state (localized label, shiny gold glow, enemy-turn hide,
// co-op Un-End Turn cancel, AI safety guard warning) and delegates clicks straight to native ForceClick().
internal sealed class CompactEndTurnBar {
    public const float BarHeight = 50f;
    private const float BannerHeight = 44f;
    private const float BannerCapSrc = 54f;

    public readonly HBoxContainer Root = new() {
        CustomMinimumSize = new Vector2(180f, BarHeight),
        SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
        MouseFilter = Control.MouseFilterEnum.Ignore
    };
    public readonly Button PingBtn = new() {
        Visible = false,
        CustomMinimumSize = new Vector2(46f, 40f),
        SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
        FocusMode = Control.FocusModeEnum.None,
        MouseDefaultCursorShape = Control.CursorShape.PointingHand
    };
    public readonly Control EndTurnControl = new() {
        CustomMinimumSize = new Vector2(120f, BannerHeight),
        SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
        SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
        MouseFilter = Control.MouseFilterEnum.Stop,
        MouseDefaultCursorShape = Control.CursorShape.PointingHand
    };

    private string labelText = "";
    private bool enabled;
    private bool hiddenOnEnemyTurn;
    private bool shinyGold;
    private bool rlRecommended;
    private bool safetyGuard;
    private bool canUnEndTurn;
    private bool ko;
    private int fontSize = 14;
    private bool hovered;
    private bool pressed;

    public CompactEndTurnBar() {
        Root.AddThemeConstantOverride("separation", 6);
        HudSkins.StyleButton(PingBtn, 8, 4);
        PingBtn.AddThemeColorOverride("font_color", HudStyle.Skill.Lightened(.22f));
        PingBtn.Pressed += OnPingClicked;
        Root.AddChild(PingBtn);

        EndTurnControl.Draw += DrawEndTurn;
        EndTurnControl.MouseEntered += () => {
            hovered = true;
            EndTurnControl.QueueRedraw();
        };
        EndTurnControl.MouseExited += () => {
            hovered = false;
            pressed = false;
            EndTurnControl.QueueRedraw();
        };
        EndTurnControl.GuiInput += OnEndTurnInput;
        Root.AddChild(EndTurnControl);
    }

    public void SetFontSize(int size) {
        if (fontSize == size) return;
        fontSize = size;
        PingBtn.AddThemeFontSizeOverride("font_size", Math.Max(11, size - 2));
        EndTurnControl.QueueRedraw();
    }

    public void Sync(Player? localPlayer, bool korean, bool recommendEndTurn, bool showGuard) {
        var ui = NCombatRoom.Instance?.Ui;
        var nativeEnd = ui?.EndTurnButton;
        var nativePing = ui?.PingButton;

        string nextLabel = korean ? "턴 종료" : "End Turn";
        bool nextEnabled = false;
        bool nextHidden = true;
        bool nextShiny = false;
        bool nextUnEnd = false;

        if (nativeEnd != null && GodotObject.IsInstanceValid(nativeEnd) && nativeEnd.IsInsideTree()) {
            try {
                nextHidden = string.Equals(nativeEnd._state.ToString(), "Hidden", StringComparison.Ordinal);
                nextEnabled = !nextHidden && nativeEnd.IsEnabled;
                nextShiny = !nextHidden && nativeEnd._isShiny;
                string liveText = SceneIndex.VisibleText(nativeEnd);
                if (!string.IsNullOrWhiteSpace(liveText)) nextLabel = liveText.Trim();
            } catch (Exception) { }
        }
        if (localPlayer != null && !nextHidden) {
            try { nextUnEnd = CombatManager.Instance.CanUnEndTurn(localPlayer); } catch (Exception) { }
        }

        // Co-op Ping button mirror
        bool showPing = false;
        bool pingEnabled = false;
        if (nativePing != null && GodotObject.IsInstanceValid(nativePing) && nativePing.IsInsideTree() && nativePing.IsVisibleInTree()) {
            try {
                bool pingHidden = string.Equals(nativePing._state.ToString(), "Hidden", StringComparison.Ordinal);
                showPing = !pingHidden;
                pingEnabled = showPing && nativePing.IsEnabled;
            } catch (Exception) { }
        }
        PingBtn.Visible = showPing;
        if (showPing) {
            PingBtn.Disabled = !pingEnabled;
            string pingLabel = korean ? "핑" : "Ping";
            if (PingBtn.Text != pingLabel) PingBtn.Text = pingLabel;
        }

        bool changed = labelText != nextLabel
            || enabled != nextEnabled
            || hiddenOnEnemyTurn != nextHidden
            || shinyGold != nextShiny
            || rlRecommended != recommendEndTurn
            || safetyGuard != showGuard
            || canUnEndTurn != nextUnEnd
            || ko != korean;

        labelText = nextLabel;
        enabled = nextEnabled;
        hiddenOnEnemyTurn = nextHidden;
        shinyGold = nextShiny;
        rlRecommended = recommendEndTurn;
        safetyGuard = showGuard;
        canUnEndTurn = nextUnEnd;
        ko = korean;

        EndTurnControl.MouseDefaultCursorShape = enabled ? Control.CursorShape.PointingHand : Control.CursorShape.Arrow;
        if (!enabled) pressed = false;
        if (changed) EndTurnControl.QueueRedraw();
    }

    private void OnEndTurnInput(InputEvent ev) {
        if (!enabled || hiddenOnEnemyTurn) return;
        if (ev is InputEventMouseButton mb && mb.ButtonIndex == MouseButton.Left) {
            if (mb.Pressed) {
                pressed = true;
                EndTurnControl.QueueRedraw();
                EndTurnControl.AcceptEvent();
            } else if (pressed) {
                pressed = false;
                EndTurnControl.QueueRedraw();
                if (new Rect2(Vector2.Zero, EndTurnControl.Size).HasPoint(mb.Position))
                    TriggerNativeEndTurn();
                EndTurnControl.AcceptEvent();
            }
        }
    }

    private static void TriggerNativeEndTurn() {
        var nativeEnd = NCombatRoom.Instance?.Ui?.EndTurnButton;
        if (nativeEnd == null || !GodotObject.IsInstanceValid(nativeEnd) || !nativeEnd.IsInsideTree()) return;
        try {
            if (nativeEnd.IsEnabled) nativeEnd.ForceClick();
        } catch (Exception) { }
    }

    private static void OnPingClicked() {
        var nativePing = NCombatRoom.Instance?.Ui?.PingButton;
        if (nativePing == null || !GodotObject.IsInstanceValid(nativePing) || !nativePing.IsInsideTree()) return;
        try {
            if (nativePing.IsEnabled) nativePing.ForceClick();
        } catch (Exception) { }
    }

    private void DrawEndTurn() {
        var s = EndTurnControl.Size;
        if (s.X < 40f || s.Y < 20f) return;

        bool useGold = (shinyGold || rlRecommended || canUnEndTurn) && enabled && !hiddenOnEnemyTurn;
        var tex = useGold ? HudSkins.CombatEndTurnGoldTex : HudSkins.CombatEndTurnSlateTex;
        Color mod;
        if (hiddenOnEnemyTurn) {
            mod = new Color(0.55f, 0.58f, 0.62f, 0.34f);
        } else if (!enabled) {
            mod = new Color(0.62f, 0.65f, 0.68f, 0.58f);
        } else if (canUnEndTurn) {
            mod = pressed ? new Color(0.92f, 0.45f, 0.44f, 0.98f)
                : hovered ? new Color(1.14f, 0.62f, 0.60f, 1f)
                : new Color(1.04f, 0.54f, 0.52f, 0.98f);
        } else if (safetyGuard && !useGold) {
            mod = pressed ? new Color(0.94f, 0.74f, 0.48f, 0.98f)
                : hovered ? new Color(1.16f, 0.94f, 0.64f, 1f)
                : new Color(1.08f, 0.86f, 0.56f, 0.98f);
        } else {
            float gain = pressed ? 0.88f : hovered ? 1.13f : 1f;
            mod = new Color(gain, gain, gain, 1f);
        }

        if (HudIcons.Safe(tex) is { } safeTex) {
            HudSkins.DrawHorizontal3Slice(EndTurnControl, safeTex, new Rect2(Vector2.Zero, s), BannerCapSrc, BannerCapSrc, mod);
        } else {
            EndTurnControl.DrawRect(new Rect2(Vector2.Zero, s), useGold ? HudStyle.Warm : HudStyle.StsTealDeep);
            EndTurnControl.DrawRect(new Rect2(0.5f, 0.5f, s.X - 1f, s.Y - 1f), useGold ? HudStyle.Gold : HudStyle.StsRim, false, 1.5f);
        }

        string display = hiddenOnEnemyTurn
            ? (ko ? "적의 턴" : "Enemy Turn")
            : safetyGuard && enabled && !useGold && !canUnEndTurn
                ? "⚠ " + labelText
                : labelText;

        int px = Math.Clamp(fontSize + 2, 13, 19);
        var textDim = HudStyle.Bold.GetStringSize(display, HorizontalAlignment.Left, -1, px);
        if (textDim.X > s.X - 44f && px > 12) {
            px = Math.Max(12, px - 2);
            textDim = HudStyle.Bold.GetStringSize(display, HorizontalAlignment.Left, -1, px);
        }

        bool showHotkey = enabled && !hiddenOnEnemyTurn && !canUnEndTurn && (textDim.X + 36f < s.X - 40f);
        float keyW = showHotkey ? 18f : 0f;
        float gap = showHotkey ? 7f : 0f;
        float totalW = textDim.X + gap + keyW;
        float startX = (s.X - totalW) * 0.5f;
        float midY = s.Y * 0.5f;
        float baseY = midY + (HudStyle.Bold.GetAscent(px) - HudStyle.Bold.GetHeight(px) * 0.5f);

        Color ink = hiddenOnEnemyTurn ? new Color(HudStyle.Muted.R, HudStyle.Muted.G, HudStyle.Muted.B, 0.55f)
            : !enabled ? HudStyle.Muted
            : canUnEndTurn ? HudStyle.StsCream
            : useGold ? HudStyle.Gold.Lightened(.36f)
            : HudStyle.StsCream;

        EndTurnControl.DrawString(HudStyle.Bold, new Vector2(startX + 1.2f, baseY + 1.4f), display, HorizontalAlignment.Left, -1, px,
            new Color(0f, 0f, 0f, hiddenOnEnemyTurn ? 0.35f : 0.85f));
        EndTurnControl.DrawString(HudStyle.Bold, new Vector2(startX, baseY), display, HorizontalAlignment.Left, -1, px, ink);

        if (showHotkey) {
            float kx = startX + textDim.X + gap;
            float kh = 16f;
            var kRect = new Rect2(kx, midY - kh * 0.5f, keyW, kh);
            EndTurnControl.DrawRect(kRect, new Color(0.04f, 0.06f, 0.08f, 0.52f));
            EndTurnControl.DrawRect(kRect, new Color(HudStyle.StsCream.R, HudStyle.StsCream.G, HudStyle.StsCream.B, 0.28f), false, 1f);
            int kPx = 10;
            var kd = HudStyle.Bold.GetStringSize("E", HorizontalAlignment.Left, -1, kPx);
            float kBaseY = midY + (HudStyle.Bold.GetAscent(kPx) - HudStyle.Bold.GetHeight(kPx) * 0.5f);
            EndTurnControl.DrawString(HudStyle.Bold, new Vector2(kx + (keyW - kd.X) * 0.5f, kBaseY), "E", HorizontalAlignment.Left, -1, kPx,
                new Color(HudStyle.StsCream.R, HudStyle.StsCream.G, HudStyle.StsCream.B, 0.72f));
        }
    }
}
