using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Layout;
using Avalonia.Media;
using Markdig;
using Markdig.Extensions.Tables;
using Markdig.Extensions.TaskLists;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using Planstash.Desktop.Resources;
using MarkdownBlock = Markdig.Syntax.Block;
using MarkdownInline = Markdig.Syntax.Inlines.Inline;

namespace Planstash.Desktop.Controls;

/// <summary>
/// Renders Markdown as native controls. HTML is shown as text, images are never loaded and
/// links are not clickable, so previewing a document cannot reach the network.
/// </summary>
public sealed class MarkdownView : ContentControl
{
    public static readonly StyledProperty<string?> TextProperty = AvaloniaProperty.Register<MarkdownView, string?>(nameof(Text));

    private static readonly MarkdownPipeline Pipeline =
        new MarkdownPipelineBuilder().UsePipeTables().UseTaskLists().UseYamlFrontMatter().DisableHtml().Build();

    private static readonly FontFamily Mono = new("Menlo, Consolas, monospace");

    public string? Text
    {
        get => GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property != TextProperty) return;
        var panel = new StackPanel { Spacing = 8 };
        foreach (var block in Markdig.Markdown.Parse(Text ?? "", Pipeline)) Add(panel, block);
        Content = panel;
    }

    private static void Add(Panel panel, MarkdownBlock block)
    {
        switch (block)
        {
            case Markdig.Extensions.Yaml.YamlFrontMatterBlock:
                break;
            case HeadingBlock heading:
                var title = Paragraph(heading.Inline);
                title.FontSize = heading.Level switch { 1 => 22, 2 => 18, 3 => 16, _ => 14 };
                title.FontWeight = FontWeight.SemiBold;
                panel.Children.Add(title);
                break;
            case ParagraphBlock paragraph:
                panel.Children.Add(Paragraph(paragraph.Inline));
                break;
            case ListBlock list:
                var number = 1;
                foreach (var item in list.OfType<ListItemBlock>())
                {
                    var body = new StackPanel { Spacing = 4 };
                    foreach (var child in item) Add(body, child);
                    var row = new DockPanel();
                    var marker = new TextBlock { Text = list.IsOrdered ? $"{number++}." : "•", Width = 24 };
                    DockPanel.SetDock(marker, Dock.Left);
                    row.Children.Add(marker);
                    row.Children.Add(body);
                    panel.Children.Add(row);
                }
                break;
            case CodeBlock code:
                panel.Children.Add(Boxed(new SelectableTextBlock
                {
                    Text = code.Lines.ToString(),
                    FontFamily = Mono,
                    TextWrapping = TextWrapping.Wrap,
                }));
                break;
            case QuoteBlock quote:
                var quoted = new StackPanel { Spacing = 6 };
                foreach (var child in quote) Add(quoted, child);
                panel.Children.Add(new Border
                {
                    BorderBrush = Brushes.Gray,
                    BorderThickness = new Thickness(3, 0, 0, 0),
                    Padding = new Thickness(10, 0),
                    Child = quoted,
                });
                break;
            case Table table:
                panel.Children.Add(Grid(table));
                break;
            case ThematicBreakBlock:
                panel.Children.Add(new Border { Height = 1, Background = Brushes.Gray, Opacity = 0.4 });
                break;
            case ContainerBlock container:
                foreach (var child in container) Add(panel, child);
                break;
        }
    }

    private static Grid Grid(Table table)
    {
        var rows = table.OfType<TableRow>().ToList();
        var columns = rows.Count == 0 ? 0 : rows.Max(r => r.Count);
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions(string.Join(",", Enumerable.Repeat("*", columns))) };
        for (var y = 0; y < rows.Count; y++)
        {
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            for (var x = 0; x < rows[y].Count; x++)
            {
                var content = new StackPanel();
                foreach (var child in (TableCell)rows[y][x]) Add(content, child);
                var cell = new Border
                {
                    BorderBrush = Brushes.Gray,
                    BorderThickness = new Thickness(0, 0, 0, 0.5),
                    Padding = new Thickness(6, 4),
                    Child = content,
                };
                if (rows[y].IsHeader) cell.Background = new SolidColorBrush(Colors.Gray, 0.15);
                Avalonia.Controls.Grid.SetRow(cell, y);
                Avalonia.Controls.Grid.SetColumn(cell, x);
                grid.Children.Add(cell);
            }
        }
        return grid;
    }

    private static Border Boxed(Control child) => new()
    {
        Background = new SolidColorBrush(Colors.Gray, 0.15),
        CornerRadius = new CornerRadius(6),
        Padding = new Thickness(10),
        HorizontalAlignment = HorizontalAlignment.Stretch,
        Child = child,
    };

    private static SelectableTextBlock Paragraph(ContainerInline? inline)
    {
        var text = new SelectableTextBlock { TextWrapping = TextWrapping.Wrap, Inlines = [] };
        Append(text.Inlines, inline, FontWeight.Normal, FontStyle.Normal);
        return text;
    }

    private static void Append(InlineCollection target, MarkdownInline? inline, FontWeight weight, FontStyle style)
    {
        Run Run(string value) => new(value) { FontWeight = weight, FontStyle = style };

        switch (inline)
        {
            case LiteralInline literal:
                target.Add(Run(literal.Content.ToString()));
                break;
            case CodeInline code:
                var run = Run(code.Content);
                run.FontFamily = Mono;
                target.Add(run);
                break;
            case LineBreakInline lineBreak:
                target.Add(Run(lineBreak.IsHard ? "\n" : " "));
                break;
            case TaskList task:
                target.Add(Run(task.Checked ? "☑" : "☐"));
                break;
            case AutolinkInline auto:
                target.Add(Run(auto.Url));
                break;
            case EmphasisInline emphasis:
                foreach (var child in emphasis)
                    Append(target, child,
                        emphasis.DelimiterCount >= 2 ? FontWeight.Bold : weight,
                        emphasis.DelimiterCount == 1 ? FontStyle.Italic : style);
                break;
            case LinkInline link:
                if (link.IsImage) target.Add(Run(Strings.ImagePlaceholder + " "));
                foreach (var child in link) Append(target, child, weight, style);
                if (!link.IsImage && link.Url is { Length: > 0 }) target.Add(Run($" ({link.Url})"));
                break;
            case ContainerInline container:
                foreach (var child in container) Append(target, child, weight, style);
                break;
        }
    }
}
