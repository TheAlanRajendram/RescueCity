using System.Collections.Generic;
using System.Threading.Tasks;
using RescueCity.Contracts;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace RescueCity.UI
{
    /// <summary>
    /// Conversation box (IDialog). Answers with 1-4, arrows / D-pad + Submit, or the mouse. Input is ignored for the
    /// first 250 ms so a held button can't skip it. Sets IGameState.Mode = Dialog while open and restores the previous
    /// mode afterwards. Calls made while a dialog is open are queued.
    /// </summary>
    public sealed class DialogView : IDialog
    {
        public const float InputDelay = 0.25f;

        public VisualElement Root { get; }
        readonly UiInput _input;
        readonly Label _speaker, _text;
        readonly VisualElement _choices;
        readonly List<Button> _buttons = new List<Button>();
        TaskCompletionSource<int> _tcs;
        Task _queue = Task.CompletedTask;
        float _openedAt;
        int _focus;
        GameMode? _previousMode;
        float _navRepeatAt;

        public bool IsOpen => _tcs != null;
        public int FocusIndex => _focus;
        public IReadOnlyList<Button> Buttons => _buttons;

        public DialogView(VisualElement parent, UiInput input)
        {
            _input = input;
            Root = UiKit.Div(parent, "dialog-layer");
            Root.name = "dialog";
            Root.pickingMode = PickingMode.Ignore;
            var box = UiKit.Div(Root, "panel", "dialog");
            var head = UiKit.Div(box, "dialog__head");
            UiKit.Icon(head, IconKind.Radio, "dialog__speaker-icon");
            _speaker = UiKit.Text(head, "", "dialog__speaker");
            _text = UiKit.Text(box, "", "dialog__text");
            _choices = UiKit.Div(box, "dialog__choices");
            UiKit.Show(Root, false);
        }

        public Task<int> Show(string speaker, string text, IReadOnlyList<string> choices)
        {
            var prev = _queue;
            var t = ShowAfter(prev, speaker, text, choices);
            _queue = t;
            return t;
        }

        async Task<int> ShowAfter(Task previous, string speaker, string text, IReadOnlyList<string> choices)
        {
            try
            {
                await previous;
            }
            catch
            {
                // A failed earlier dialog must not block later ones.
            }
            return await Open(speaker, text, choices);
        }

        Task<int> Open(string speaker, string text, IReadOnlyList<string> choices)
        {
            _tcs = new TaskCompletionSource<int>();
            _openedAt = Time.unscaledTime;
            _speaker.text = string.IsNullOrEmpty(speaker) ? "" : speaker.ToUpperInvariant();
            _text.text = UiKit.RichText(text);
            _choices.Clear();
            _buttons.Clear();
            var list = choices != null && choices.Count > 0 ? choices : new[] { "OK" };
            int n = Mathf.Min(4, list.Count);
            for (int i = 0; i < n; i++)
            {
                int index = i;
                var b = new Button { focusable = false };
                b.RegisterCallback<ClickEvent>(_ => Pick(index));
                b.AddToClassList("btn");
                b.AddToClassList("btn--choice");
                var num = UiKit.Text(b, (i + 1).ToString(), "btn__num");
                num.pickingMode = PickingMode.Ignore;
                var lbl = UiKit.Text(b, UiKit.RichText(list[i]), "btn__label");
                lbl.pickingMode = PickingMode.Ignore;
                b.RegisterCallback<PointerEnterEvent>(_ => SetFocus(index));
                _choices.Add(b);
                _buttons.Add(b);
            }
            _focus = 0;
            Highlight();
            UiKit.Show(Root, true);
            Root.RemoveFromClassList("dialog-layer--in");
            Root.schedule.Execute(() => Root.AddToClassList("dialog-layer--in")).StartingIn(16);
            if (GameServices.TryGet<IGameState>(out var gs))
            {
                _previousMode = gs.Mode == GameMode.Dialog ? GameMode.Play : gs.Mode;
                gs.Mode = GameMode.Dialog;
            }
            GameEvents.RaiseSound(UiSound.Open);
            return _tcs.Task;
        }

        bool Ready => Time.unscaledTime - _openedAt >= InputDelay;

        public bool Pick(int index)
        {
            if (_tcs == null || !Ready || index < 0 || index >= _buttons.Count) return false;
            var tcs = _tcs;
            _tcs = null;
            UiKit.Show(Root, false);
            if (_previousMode.HasValue && GameServices.TryGet<IGameState>(out var gs) && gs.Mode == GameMode.Dialog) gs.Mode = _previousMode.Value;
            _previousMode = null;
            GameEvents.RaiseSound(UiSound.Click);
            tcs.TrySetResult(index);
            return true;
        }

        public void Move(int delta)
        {
            if (_buttons.Count == 0) return;
            SetFocus((_focus + delta + _buttons.Count) % _buttons.Count);
        }

        void SetFocus(int i)
        {
            if (i == _focus) return;
            _focus = i;
            Highlight();
        }

        void Highlight()
        {
            for (int i = 0; i < _buttons.Count; i++) UiKit.SetClass(_buttons[i], "btn--focus", i == _focus);
        }

        public void Tick(float dt)
        {
            if (_tcs == null || !Ready) return;
            for (int i = 0; i < _buttons.Count; i++)
            {
                if (_input != null && _input.WasChoicePressed(i + 1))
                {
                    Pick(i);
                    return;
                }
            }
            var nav = _input?.UiAction("Navigate");
            float y = nav != null && nav.enabled ? nav.ReadValue<Vector2>().y : 0f;
            if (Mathf.Abs(y) > 0.5f)
            {
                if (Time.unscaledTime >= _navRepeatAt)
                {
                    Move(y > 0 ? -1 : 1);
                    _navRepeatAt = Time.unscaledTime + (_navRepeatAt <= 0 ? 0.4f : 0.18f);
                }
            }
            else _navRepeatAt = 0;
            if (_input != null && (_input.WasPressed(UiInput.Submit) || _input.WasPressed(UiInput.Interact))) Pick(_focus);
        }
    }
}
