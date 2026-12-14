using System.Collections.ObjectModel;
using Planstash.Core.Models;
using Terminal.Gui.App;
using Terminal.Gui.Input;
using Terminal.Gui.ViewBase;
using Terminal.Gui.Views;

namespace Planstash.Cli.Tui;

/// <summary>The Terminal.Gui layout over <see cref="TuiModel"/>: a list, the selected plan and a search box.</summary>
internal static class TuiScreen
{
    private const string Keys = "o open  p progress  c closed  x cancel  h/H priority  t tags  f filter  / search  r reload  q quit";

    public static void Run(TuiModel model)
    {
        using var app = Application.Create().Init();
        using var window = new Window();
        var search = new TextField { X = 8, Y = 0, Width = Dim.Fill() };
        var list = new ListView { X = 0, Y = 1, Width = Dim.Percent(55), Height = Dim.Fill(1) };
        var detail = new Markdown { X = Pos.Right(list) + 1, Y = 1, Width = Dim.Fill(), Height = Dim.Fill(1), CanFocus = true };
        var status = new Label { X = 0, Y = Pos.AnchorEnd(1), Width = Dim.Fill(), Text = Keys };
        // Replaces the key line while tags are typed.
        var tagLabel = new Label { X = 0, Y = Pos.AnchorEnd(1), Text = "Tags (a -b):", Visible = false };
        var tags = new TextField { X = 13, Y = Pos.AnchorEnd(1), Width = Dim.Fill(), Visible = false };
        window.Add(new Label { X = 0, Y = 0, Text = "Search:" }, search, list, detail, status, tagLabel, tags);

        var selected = 0;
        void ShowDetail() => detail.Text = model.Detail(list.SelectedItem ?? -1);
        void Show()
        {
            list.SetSource(new ObservableCollection<string>(model.Rows));
            if (model.Plans.Count > 0) list.SelectedItem = Math.Clamp(selected, 0, model.Plans.Count - 1);
            window.Title = model.Title;
            status.Text = model.Message.Length > 0 ? $"{model.Message}   {Keys}" : Keys;
            ShowDetail();
        }
        void EditTags(bool editing)
        {
            tags.Visible = tagLabel.Visible = editing;
            status.Visible = !editing;
            tags.Text = "";
            if (editing) tags.SetFocus();
            else list.SetFocus();
        }
        void Change(string value)
        {
            selected = list.SelectedItem ?? 0;
            model.SetStatus(selected, value);
            Show();
        }

        list.ValueChanged += (_, _) => ShowDetail();
        search.TextChanged += (_, _) =>
        {
            model.Search = search.Text;
            model.Reload();
            selected = 0;
            Show();
        };
        // Handled at the application, before the list uses letters to jump and before Esc quits.
        app.Keyboard.KeyDown += (_, key) =>
        {
            if (tags.HasFocus)
            {
                if (key != Key.Enter && key != Key.Esc) return;
                if (key == Key.Enter)
                {
                    selected = list.SelectedItem ?? 0;
                    model.ChangeTags(selected, tags.Text);
                }
                EditTags(false);
                Show();
                key.Handled = true;
                return;
            }
            if (search.HasFocus)
            {
                if (key != Key.Enter && key != Key.Esc && key != Key.CursorDown) return;
                list.SetFocus();
                key.Handled = true;
                return;
            }
            switch (key.ToString())
            {
                case "q" or "Esc": app.RequestStop(); break;
                case "o": Change(PlanStatus.Open); break;
                case "p": Change(PlanStatus.InProgress); break;
                case "c": Change(PlanStatus.Closed); break;
                case "x": Change(PlanStatus.Cancelled); break;
                case "h":
                    selected = list.SelectedItem ?? 0;
                    model.TogglePriority(selected);
                    Show();
                    break;
                case "H":
                    model.ToggleHighOnly();
                    selected = 0;
                    Show();
                    break;
                case "t" when model.Plans.Count > 0: EditTags(true); break;
                case "f":
                    model.NextFilter();
                    selected = 0;
                    Show();
                    break;
                case "r":
                    model.Reload();
                    Show();
                    break;
                case "/": search.SetFocus(); break;
                default: return;
            }
            key.Handled = true;
        };

        model.Reload();
        Show();
        list.SetFocus();
        app.Run(window);
    }
}
