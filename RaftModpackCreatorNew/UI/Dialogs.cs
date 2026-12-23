using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine.UIElements;

namespace ModpacksMod
{
    public interface IProgress
    {
        /// <param name="value">From 0 to 1.</param>
        void Report(string text, float value);

        CancellationToken Cancelled { get; }
    }

    /// <summary>Boxes in the middle of the screen: questions, messages and progress.</summary>
    public static class Dialogs
    {
        static VisualElement parent;
        static VisualTreeAsset layout;
        static readonly List<VisualElement> open = new List<VisualElement>();
        static readonly Dictionary<VisualElement, Action> onEscape = new Dictionary<VisualElement, Action>();

        public static bool IsOpen => open.Count > 0;

        public static void Initialize(VisualElement container, VisualTreeAsset dialogLayout)
        {
            parent = container;
            layout = dialogLayout;
            open.Clear();
            onEscape.Clear();
        }

        /// <summary>Shows a box and waits for the answer.</summary>
        /// <param name="items">Lines for the list in the box, or null.</param>
        /// <returns>The number of the pressed button, starting at 0. Escape counts as the last button.</returns>
        public static Task<int> Ask(string title, string message, ICollection<string> items, params string[] buttons)
        {
            var answer = new TaskCompletionSource<int>();
            var dialog = Create(title);
            dialog.Get<Label>("message").text = message;
            dialog.Get<VisualElement>("progress").Show(false);

            var list = dialog.Get<ScrollView>("items");
            list.Show(items != null && items.Count > 0);
            foreach (var item in items ?? new string[0])
                list.Add(Elements.Text(item, "message"));

            for (var i = 0; i < buttons.Length; i++)
            {
                var index = i;
                AddButton(dialog, buttons[i], () => Answer(index));
            }

            onEscape[dialog] = () => Answer(buttons.Length - 1);
            Skin.Apply(dialog);
            return answer.Task;

            void Answer(int index)
            {
                Close(dialog);
                answer.TrySetResult(index);
            }
        }

        public static ProgressDialog ShowProgress(string title)
        {
            return new ProgressDialog(title);
        }

        /// <summary>Does the same as the last button of the topmost box.</summary>
        public static void Escape()
        {
            if (open.Count > 0 && onEscape.TryGetValue(open[open.Count - 1], out var action))
                action();
        }

        internal static VisualElement Create(string title)
        {
            var dialog = layout.Instantiate();
            dialog.pickingMode = PickingMode.Ignore;
            dialog.StretchToParentSize();
            var label = dialog.Get<Label>("title");
            label.enableRichText = false;
            label.text = title;
            dialog.Get<Label>("message").enableRichText = false;
            parent.Add(dialog);
            open.Add(dialog);
            ShowTopmost();
            return dialog;
        }

        internal static void AddButton(VisualElement dialog, string text, Action onClick)
        {
            var button = new Label(text);
            button.AddToClassList("button");
            button.AddToClassList("tex-button");
            button.OnClick(onClick);
            dialog.Get<VisualElement>("buttons").Add(button);
        }

        internal static void Close(VisualElement dialog)
        {
            dialog.RemoveFromHierarchy();
            open.Remove(dialog);
            onEscape.Remove(dialog);
            ShowTopmost();
        }

        // A question can come up while a progress box is open. Only show one box at a time.
        static void ShowTopmost()
        {
            for (var i = 0; i < open.Count; i++)
                open[i].Show(i == open.Count - 1);
        }
    }

    public class ProgressDialog : IProgress
    {
        readonly CancellationTokenSource cancel = new CancellationTokenSource();
        readonly VisualElement dialog;
        bool isClosed;

        public ProgressDialog(string title)
        {
            dialog = Dialogs.Create(title);
            dialog.Get<ScrollView>("items").Show(false);
            Dialogs.AddButton(dialog, "Cancel", () =>
            {
                cancel.Cancel();
                Report("Stopping", 1);
            });
            Skin.Apply(dialog);
        }

        public CancellationToken Cancelled => cancel.Token;

        public void Report(string text, float value)
        {
            dialog.Get<Label>("message").text = text;
            dialog.Get<VisualElement>("progress-value").style.width = Length.Percent(Math.Max(0, Math.Min(1, value)) * 100);
        }

        public void Close()
        {
            if (isClosed)
                return;
            isClosed = true;
            Dialogs.Close(dialog);
        }
    }
}
