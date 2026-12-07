using DualRoster.Shared;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DualRoster.ClubBranding;

internal sealed class ClubBrandingEditor : IDisposable
{
    internal const string PanelName = "DualRosterClubBranding";
    internal const string FullNameField = "ClubBrandingFullName";
    internal const string ShortNameField = "ClubBrandingShortName";
    internal const string LogoPreview = "ClubBrandingLogoPreview";
    internal const string ChooseLogoButton = "ClubBrandingChooseLogo";
    internal const string SaveButton = "ClubBrandingSave";

    private readonly string _slot = SlotController.CurrentSlot;
    private readonly int _seed = GlobalValues.WorldSeed;
    private readonly DataTeam _team;
    private readonly ClubNamePreview _previousName;
    private readonly GameObject _panel;
    private readonly TMP_InputField _fullName;
    private readonly TMP_InputField _shortName;
    private readonly TMP_Text _status;
    private readonly Image _preview;
    private readonly Button _choose;
    private readonly Button _save;
    private readonly Action _close;
    private ClubLogoDraft? _logo;
    private bool _choosing;
    private bool _disposed;

    internal OrganizationWindow View { get; }

    internal ClubBrandingEditor(OrganizationWindow view, TMP_FontAsset font, Action close)
    {
        View = view;
        _team = view._team;
        _close = close;
        _previousName = ClubNames.Preview(_team);
        _panel = NativeUi.Column(view.transform, PanelName, padding: 14, gap: 7);
        ClubBrandingView.Pin(_panel, 460, 255, 54);
        _panel.AddComponent<Image>().color = new Color(.055f, .067f, .09f, .98f);

        _fullName = Field(FullNameField, UiText.T("Название", "Name"), _previousName.FullName, font);
        _shortName = Field(ShortNameField, UiText.T("Короткое название", "Short name"), _previousName.ShortName, font);
        var logoRow = NativeUi.Row(_panel.transform, "Logo", 52);
        var preview = NativeUi.Rect(LogoPreview, logoRow.transform);
        var previewLayout = preview.AddComponent<LayoutElement>();
        previewLayout.minWidth = previewLayout.preferredWidth = 52;
        previewLayout.flexibleWidth = 0;
        logoRow.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
        _preview = preview.AddComponent<Image>();
        _preview.preserveAspect = true;
        _preview.raycastTarget = false;
        var currentImage = view._logo?._logo;
        _preview.sprite = ClubLogo.TryGet(_team, out var sprite) ? sprite : currentImage?.sprite;
        _preview.enabled = _preview.sprite != null;
        _choose = NativeUi.Button(logoRow.transform, UiText.T("Выбрать логотип", "Choose logo"), font, ChooseLogo, height: 40);
        _choose.name = ChooseLogoButton;

        _status = NativeUi.Label(_panel.transform, "", font, 16, 26);
        _status.color = new Color(.98f, .72f, .42f);
        var actions = NativeUi.Row(_panel.transform, "Actions", 36);
        NativeUi.Button(actions.transform, UiText.T("Отмена", "Cancel"), font, _close, height: 36);
        _save = NativeUi.Button(actions.transform, UiText.T("Сохранить", "Save"), font, Save, primary: true, height: 36);
        _save.name = SaveButton;
    }

    private TMP_InputField Field(string id, string label, string value, TMP_FontAsset font)
    {
        var row = NativeUi.Row(_panel.transform, id + "Row", 34);
        var caption = NativeUi.Label(row.transform, label, font, 17, 34);
        var captionLayout = caption.GetComponent<LayoutElement>();
        captionLayout.minWidth = captionLayout.preferredWidth = 155;
        captionLayout.flexibleWidth = 0;
        row.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
        var background = NativeUi.Rect(id, row.transform);
        NativeUi.Height(background, 34);
        var image = background.AddComponent<Image>();
        image.color = new Color(.14f, .18f, .23f, 1);
        var viewport = NativeUi.Rect("Viewport", background.transform);
        NativeUi.Stretch(viewport, 10, 2, 10, 2);
        viewport.AddComponent<RectMask2D>();
        var text = NativeUi.Label(viewport.transform, value, font, 18, 30);
        NativeUi.Stretch(text.gameObject);
        text.enableWordWrapping = false;
        text.enableAutoSizing = false;

        var field = background.AddComponent<TMP_InputField>();
        field.targetGraphic = image;
        field.textViewport = viewport.GetComponent<RectTransform>();
        field.textComponent = text;
        field.lineType = TMP_InputField.LineType.SingleLine;
        field.richText = false;
        field.text = value;
        return field;
    }

    private void ChooseLogo()
    {
        if (!IsCurrent() || _choosing) return;
        _choosing = true;
        _choose.interactable = _save.interactable = false;
        try { ClubLogo.Choose(SetLogo); }
        catch (Exception error)
        {
            Plugin.Logger.LogWarning($"Could not open the logo picker: {error.Message}");
            SetLogo(null, UiText.T("Не удалось открыть выбор файла.", "The file picker could not open."));
        }
    }

    internal void SetLogo(ClubLogoDraft? draft, string? error)
    {
        _choosing = false;
        if (!IsCurrent()) { draft?.Dispose(); return; }
        _choose.interactable = _save.interactable = true;
        _status.text = error ?? "";
        if (draft == null) return;
        var previous = _logo;
        _logo = draft;
        _preview.sprite = draft.Sprite;
        _preview.enabled = true;
        previous?.Dispose();
    }

    private void Save()
    {
        if (!IsCurrent() || _choosing) return;
        var name = ClubNames.Validate(_team, _fullName.text, _shortName.text);
        if (!name.IsValid) { _status.text = name.Error; return; }
        var rename = name.FullName != _previousName.FullName || name.ShortName != _previousName.ShortName;
        if (!rename && _logo == null) { _close(); return; }

        ClubLogoSnapshot? previousLogo = null;
        if (_logo is { } logo && (!ClubLogo.TryCapture(_team, out previousLogo, out var logoError) ||
            previousLogo == null || !ClubLogo.TryApply(_team, logo, out logoError)))
        {
            _status.text = logoError ?? UiText.T("Не удалось сохранить логотип.", "The logo could not be saved.");
            return;
        }
        if (rename && !ClubNames.TryApply(_team, name.FullName, name.ShortName, out var error))
        {
            _status.text = previousLogo != null && !ClubLogo.TryRestore(_team, previousLogo, out _)
                ? UiText.T("Логотип обновился. Название сохранить не удалось.", "The logo changed. The name could not be saved.") : error;
            return;
        }

        try { SlotController.AutoSave(); }
        catch (Exception saveError)
        {
            Plugin.Logger.LogWarning($"Club branding was applied but autosave failed: {saveError.Message}");
            _status.text = UiText.T("Изменения применены. Сохрани карьеру вручную.", "Changes applied. Save your career manually.");
            RefreshNativeViews();
            return;
        }
        _close();
        RefreshNativeViews();
    }

    private void RefreshNativeViews()
    {
        UnityEngine.Object.FindObjectOfType<TopMenuLogoAndName>()?.Init();
        View.Renew();
    }

    private bool IsCurrent() => !_disposed && View != null && View.gameObject.activeInHierarchy &&
        View._team?.Id == _team.Id && ClubBrandingView.CanEdit(_team) &&
        SlotController.CurrentSlot == _slot && GlobalValues.WorldSeed == _seed;

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _logo?.Dispose();
        if (_panel != null)
        {
            _panel.SetActive(false);
            UnityEngine.Object.Destroy(_panel);
        }
    }
}
