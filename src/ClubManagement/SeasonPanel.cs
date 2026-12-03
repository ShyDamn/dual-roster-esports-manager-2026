using DualRoster.Bounty;
using DualRoster.AcademyPathway;
using DualRoster.Circuit;
using DualRoster.Development;
using DualRoster.IdentityMedia;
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
        heading.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
        var headingLabel = NativeUi.Label(heading.transform, "Dual Roster", _font, 28);
        headingLabel.GetComponent<LayoutElement>().flexibleWidth = 1;
        var close = NativeUi.Button(heading.transform, UiText.T("Закрыть", "Close"), _font, Close);
        close.GetComponent<LayoutElement>().preferredWidth = 150;
        close.GetComponent<LayoutElement>().flexibleWidth = 0;
        var tools = ClubOperationsPanel.Scroll(body.transform);
        NativeUi.Label(tools, UiText.T("Сезон клуба", "Club season"), _font, 22, 36);
        var events = NativeUi.Row(tools, "SeasonEvents", 116).transform;
        Tool(events, UiText.T("Путь в Pro League", "Open cups to Pro League"),
            UiText.T("Выиграйте открытый кубок и региональный финал, чтобы подняться на следующий уровень.",
                "Win an open cup and a regional final to move up the circuit."), OpenCups.OpenCups.Show);
        Tool(events, UiText.T("Кубок Bounty", "Bounty Cup"),
            UiText.T("Выберите соперника из верхней корзины и сыграйте за награду.",
                "Draft an opponent from the top pot and play for the bounty."), BountyCupPanel.Show);
        var preparation = NativeUi.Row(tools, "SeasonPreparation", 116).transform;
        Tool(preparation, UiText.T("Ротация карт и буткемп", "Map rotation and bootcamp"),
            UiText.T("Объявить новую карту и запланировать неделю подготовки.", "Announce a new map and book a week of focused practice."), MapRotationPanel.Show);
        Tool(preparation, UiText.T("Обязательства перед спонсорами", "Sponsor obligations"),
            UiText.T("Назначьте медиадень и интервью, следите за выступлениями и выплатами.",
                "Schedule media work and track match exposure and payments."), SponsorObligationsPanel.Show);
        NativeUi.Label(tools, UiText.T("Составы и бюджет", "Rosters and finances"), _font, 22, 36);
        var squads = NativeUi.Row(tools, "ClubSquads", 116).transform;
        Tool(squads, UiText.T("Академия и составы", "Academy and rosters"),
            UiText.T("Отдельная база, тренер, PR и пятёрки на разные турниры.",
                "Separate academy facilities, coach, PR and event lineups."), ClubOperationsPanel.Show);
        Tool(squads, UiText.T("Набор и трансферы академии", "Academy intake and transfers"),
            UiText.T("Просмотры новичков, повышение в основу и продажа состава.",
                "Trial young players, promote them, or sell a roster."), AcademyPathwayPanel.Show);
        var finances = NativeUi.Row(tools, "ClubFinances", 116).transform;
        Tool(finances, UiText.T("Прогноз на 90 дней", "90-day forecast"),
            UiText.T("Планируемые траты, остаток и дата возможного дефицита.",
                "Planned expenses, projected cash, and the first potential shortage."), _ => FinanceReportPanel.ShowFromClub(true));
        Tool(finances, UiText.T("Отчёт скаута", "Scout report"),
            UiText.T("Динамика молодых игроков и настройка появления талантов.",
                "Youth progress and the new-talent setting."), _ => DevelopmentPanel.Show());
        var logistics = NativeUi.Row(tools, "ClubLogistics", 116).transform;
        Tool(logistics, UiText.T("Поездки на LAN", "LAN travel"),
            UiText.T("Расходы на поездки и ожидаемые возмещения по составам.",
                "Travel costs and expected reimbursements for each roster."), LanTravelProfilePanel.Show);
        Tool(logistics, UiText.T("Годовая выплата клубу", "Annual club incentive"),
            UiText.T("Аудитория матчей, участие и ожидаемая годовая выплата.",
                "Match audience, event attendance, and the projected yearly award."), AnnualCircuitIncentivePanel.Show);
        if (WorkshopImageRecovery.CacheAvailable) AddPhotoSetting(tools);
    }

    internal static void Show(Transform parent)
    {
        var active = parent.Find("DualRosterSeasonPanel");
        if (active == null || !active.gameObject.activeSelf) _ = new SeasonPanel(parent);
    }

    private void Tool(Transform body, string title, string purpose, Action<Transform> open)
    {
        var card = NativeUi.Column(body, "SeasonTool", 12, 6);
        var width = card.AddComponent<LayoutElement>();
        width.minWidth = width.preferredWidth = 0;
        width.flexibleWidth = 1;
        NativeUi.Button(card.transform, title, _font, () => { Close(); open(_parent); });
        NativeUi.Label(card.transform, purpose, _font, 19, 48);
    }

    private void AddPhotoSetting(Transform tools)
    {
        TMP_Text? label = null;
        var button = NativeUi.Button(tools, PhotoSettingText(), _font, () =>
        {
            WorkshopImageRecovery.SetEnabled(!WorkshopImageRecovery.Enabled);
            if (label != null) label.text = PhotoSettingText();
        });
        label = button.GetComponentInChildren<TMP_Text>();
        NativeUi.Label(tools, UiText.T("Использует уже скачанный набор Real images. После переключения заново откройте карточку игрока.",
            "Uses the downloaded Real images pack. Reopen a player profile after changing this setting."), _font, 18, 46);
    }

    private static string PhotoSettingText() => WorkshopImageRecovery.Enabled
        ? UiText.T("Фото из Real images офлайн · вкл.", "Real images offline · On")
        : UiText.T("Фото из Real images офлайн · выкл.", "Real images offline · Off");

    private void Close()
    {
        _root.SetActive(false);
        UnityEngine.Object.Destroy(_root);
    }
}
