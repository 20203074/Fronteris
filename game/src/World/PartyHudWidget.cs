#nullable enable
using System.Collections.Generic;
using Godot;

namespace Fronteris.World;

/// <summary>
/// Lightweight Left-Middle Party Mini HUD:
///   - Completely HIDDEN during 1-player offline play (zero visual clutter!)
///   - Automatically appears ONLY when 2+ party members are connected in an ENet party session
///   - Displays compact member rows (Role, Name, Class, Current Region) and respects [H] HUD toggle.
/// </summary>
public partial class PartyHudWidget : PanelContainer
{
    private Font? _font;
    private Label? _headerLabel;
    private VBoxContainer? _rowsBox;

    public override void _Ready()
    {
        AnchorLeft = 0.0f;
        AnchorTop = 0.5f;
        AnchorRight = 0.0f;
        AnchorBottom = 0.5f;
        OffsetLeft = 14.0f;
        OffsetTop = -84.0f;
        OffsetRight = 258.0f;
        OffsetBottom = 40.0f;
        MouseFilter = MouseFilterEnum.Ignore;

        _font = new SystemFont
        {
            FontNames = new[] { "Malgun Gothic", "NanumGothic", "Noto Sans KR", "Sans-Serif" },
            FontWeight = 600,
        };

        AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(0.05f, 0.08f, 0.12f, 0.80f),
            BorderColor = new Color(0.45f, 0.86f, 0.96f, 0.62f),
            BorderWidthLeft = 1, BorderWidthTop = 1, BorderWidthRight = 1, BorderWidthBottom = 1,
            CornerRadiusTopLeft = 6, CornerRadiusTopRight = 6, CornerRadiusBottomRight = 6, CornerRadiusBottomLeft = 6,
            ContentMarginLeft = 10, ContentMarginTop = 7, ContentMarginRight = 10, ContentMarginBottom = 7,
        });

        var vbox = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        vbox.AddThemeConstantOverride("separation", 4);
        AddChild(vbox);

        _headerLabel = new Label
        {
            Text = "◈ 파티원 (2/4)",
            MouseFilter = MouseFilterEnum.Ignore,
        };
        _headerLabel.AddThemeFontOverride("font", _font);
        _headerLabel.AddThemeFontSizeOverride("font_size", 12);
        _headerLabel.AddThemeColorOverride("font_color", new Color(0.62f, 0.95f, 1.0f, 1.0f));
        vbox.AddChild(_headerLabel);

        _rowsBox = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        _rowsBox.AddThemeConstantOverride("separation", 3);
        vbox.AddChild(_rowsBox);

        Visible = false;
    }

    public void UpdatePartyState(
        bool isNetworkActive,
        int maxPartySize,
        WaystoneUnlockScope waystoneScope,
        IReadOnlyList<PartyMemberState> members,
        string localRegionId)
    {
        if (!isNetworkActive || members.Count < 2)
        {
            Visible = false;
            return;
        }

        Visible = true;
        string scopeTag = WorldProgressState.GetWaystoneScopeLabel(waystoneScope);
        if (_headerLabel != null)
        {
            _headerLabel.Text = $"◈ 파티 ({members.Count}/{maxPartySize}) · {scopeTag}";
        }

        if (_rowsBox == null) return;
        foreach (Node ch in _rowsBox.GetChildren()) ch.QueueFree();

        foreach (PartyMemberState m in members)
        {
            string roleTag = m.IsHost ? "호스트" : "파티";
            string clsName = ENetPartySessionTransport.ResolveClassDisplayName(m.ClassId);
            string regName = ENetPartySessionTransport.ResolveRegionDisplayName(m.RegionId);
            bool sameRegion = string.Equals(m.RegionId, localRegionId, System.StringComparison.OrdinalIgnoreCase);

            var lbl = new Label
            {
                Text = $"● [{roleTag}] {m.PlayerName} ({clsName})\n   └ {regName}{(sameRegion ? "" : " (타 지역)")}",
                MouseFilter = MouseFilterEnum.Ignore,
            };
            lbl.AddThemeFontOverride("font", _font);
            lbl.AddThemeFontSizeOverride("font_size", 11);
            lbl.AddThemeColorOverride("font_color", m.IsHost
                ? new Color(1.0f, 0.92f, 0.62f, 0.96f)
                : (sameRegion ? new Color(0.76f, 0.98f, 0.88f, 0.96f) : new Color(0.68f, 0.74f, 0.80f, 0.88f)));
            _rowsBox.AddChild(lbl);
        }
    }
}
