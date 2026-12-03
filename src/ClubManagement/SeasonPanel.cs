using DualRoster.Bounty;
using DualRoster.MapRotation;
using DualRoster.Shared;
using DualRoster.SponsorObligations;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DualRoster.ClubManagement;

internal sealed class SeasonPanel
{
    private readonly GameObject _root;
    private readonly Transform _parent;
    private readonly TMP_FontAsset _font;

    private SeasonPanel(Transform parent)
    {
        _parent = parent;
        _root = NativeUi.Overlay(parent, "DualRosterSeasonPanel", out _font);
        _root.GetComponent<Canvas>().sortingOrder = 203;
        var body = NativeUi.Column(_root.transform, "SeasonBody", 0, 16);
        NativeUi.Stretch(body, 64, 48, 64, 48);
        var heading = NativeUi.Row(body.transform, "Heading", 48);
        NativeUi.Label(heading.transform, UiText.T("Сезон клуба", "Club season"), _font, 28);
        var close = NativeUi.Button(heading.transform, UiText.T("Закрыть", "Close"), _font, Close);
        close.GetComponent<LayoutElement>().preferredWidth = 150;
        close.GetComponent<LayoutElement>().flexibleWidth = 0;
        var tools = ClubOperationsPanel.Scroll(body.transform);
        Tool(tools, UiText.T("Путь в Pro League", "Open cups to Pro League"),
            UiText.T("Выиграйте открытый кубок и региональный финал, чтобы подняться на следующий уровень.",
                "Win an open cup and a regional final to move up the circuit."), OpenCups.OpenCups.Show);
        Tool(tools, UiText.T("Кубок Bounty", "Bounty Cup"),
            UiText.T("Выберите соперника из верхней корзины и сыграйте за награду.",
                "Draft an opponent from the top pot and play for the bounty."), BountyCupPanel.Show);
        Tool(tools, UiText.T("Ротация карт и буткемп", "Map rotation and bootcamp"),
            UiText.T("Объявить новую карту и запланировать неделю подготовки.", "Announce a new map and book a week of focused practice."), MapRotationPanel.Show);
        Tool(tools, UiText.T("Обязательства перед спонсорами", "Sponsor obligations"),
            UiText.T("Назначьте медиадень и интервью, следите за выступлениями и выплатами.",
                "Schedule media work and track match exposure and payments."), SponsorObligationsPanel.Show);
    }

    internal static void Show(Transform parent) => _ = new SeasonPanel(parent);

    private void Tool(Transform body, string title, string purpose, Action<Transform> open)
    {
        var card = NativeUi.Column(body, "SeasonTool", 12, 6);
        NativeUi.Button(card.transform, title, _font, () => { Close(); open(_parent); });
        NativeUi.Label(card.transform, purpose, _font, 19, 48);
    }

    private void Close()
    {
        _root.SetActive(false);
        UnityEngine.Object.Destroy(_root);
    }
}
