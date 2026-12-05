using DualRoster.Shared;
using HarmonyLib;
using TMPro;
using UnityEngine.UI;

namespace DualRoster.CareerPeople;

internal sealed class RestLetters
{
    private static RestLetters? _open;
    private readonly EmailView _view;
    private readonly bool _footerVisible;
    private readonly bool _containerVisible;
    private readonly bool _outcomeVisible;
    private readonly NativeButton _accept;
    private readonly NativeButton _defer;

    private RestLetters(EmailView view)
    {
        _view = view;
        _footerVisible = view._footerContainer.activeSelf;
        _containerVisible = view._btnContainer.activeSelf;
        _outcomeVisible = view._message != null && view._message.gameObject.activeSelf;
        _accept = new NativeButton(view._confirmBtn, view._confirmBtnText);
        _defer = new NativeButton(view._cancelBtn, view._cancelBtnText);
    }

    internal static void Restore(EmailView view)
    {
        if (_open == null || _open._view != view) return;
        var previous = _open;
        _open = null;
        previous._accept.Restore();
        previous._defer.Restore();
        if (view._message != null) view._message.gameObject.SetActive(previous._outcomeVisible);
        if (view._btnContainer != null) view._btnContainer.SetActive(previous._containerVisible);
        if (view._footerContainer != null) view._footerContainer.SetActive(previous._footerVisible);
    }

    internal static void Show(EmailView view)
    {
        var email = view.GetEmail();
        if (email == null || !RestRequests.CanReply(email) || view._footerContainer == null || view._btnContainer == null ||
            view._confirmBtn == null || view._cancelBtn == null) return;
        try
        {
            var current = new RestLetters(view);
            _open = current;
            if (view._message != null) view._message.gameObject.SetActive(false);
            view.FitBodyToFooter(true);
            view._footerContainer.SetActive(true);
            view._btnContainer.SetActive(true);
            current._accept.Bind(UiText.T("Согласовать", "Approve"), () => Reply(view, email, true));
            current._defer.Bind(UiText.T("Отложить", "Defer"), () => Reply(view, email, false));
        }
        catch (Exception e)
        {
            Restore(view);
            Plugin.Logger.LogWarning($"Could not open native rest email actions: {e.Message}");
        }
    }

    private static void Reply(EmailView view, DataEmail email, bool approve)
    {
        RestRequests.Answer(email, approve, new DateTime(GlobalValues.CurrentDate.Ticks).Date);
        if (view != null && view.gameObject.activeInHierarchy) view.Refresh();
    }

    private sealed class NativeButton
    {
        private readonly Button _button;
        private readonly TMP_Text? _label;
        private readonly Button.ButtonClickedEvent _event;
        private readonly string _text;
        private readonly bool _visible;
        private readonly bool _interactable;

        internal NativeButton(Button button, TMP_Text label)
        {
            _button = button;
            _label = label == null ? button.GetComponentInChildren<TMP_Text>(true) : label;
            _event = button.onClick;
            _text = _label == null ? "" : _label.text;
            _visible = button.gameObject.activeSelf;
            _interactable = button.interactable;
        }

        internal void Bind(string caption, Action action)
        {
            _button.onClick = new Button.ButtonClickedEvent();
            _button.onClick.AddListener((UnityEngine.Events.UnityAction)action);
            if (_label != null) _label.text = caption;
            _button.interactable = true;
            _button.gameObject.SetActive(true);
        }

        internal void Restore()
        {
            if (_button == null) return;
            _button.onClick = _event;
            if (_label != null) _label.text = _text;
            _button.interactable = _interactable;
            _button.gameObject.SetActive(_visible);
        }
    }
}

[HarmonyPatch]
internal static class RestLetterViewPatch
{
    private static IEnumerable<System.Reflection.MethodBase> TargetMethods()
    {
        yield return AccessTools.Method(typeof(EmailView), nameof(EmailView.Init), new[] { typeof(DataEmail) });
        yield return AccessTools.Method(typeof(EmailView), nameof(EmailView.Refresh));
    }

    private static void Prefix(EmailView __instance) => RestLetters.Restore(__instance);

    private static void Postfix(EmailView __instance) => RestLetters.Show(__instance);
}
