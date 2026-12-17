using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using AeroTri.Core;
using AeroTri.Ui;

namespace AeroTri.Views;

internal static class CoachView
{
    public static FrameworkElement Build(MainWindow host)
    {
        var columns = U.Even(16, Chat(host), FaqPanel(host));
        foreach (FrameworkElement child in columns.Children) child.VerticalAlignment = VerticalAlignment.Top;
        return columns;
    }

    /* ---------- чат ---------- */
    private static Border Chat(MainWindow host)
    {
        var state = host.State;
        var messages = new StackPanel();
        var scroll = new ScrollViewer { Height = 430, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = messages };

        void Add(FrameworkElement content, bool mine)
        {
            var bubble = new Border
            {
                Child = content, CornerRadius = new CornerRadius(14), Padding = new Thickness(13, 9, 13, 9),
                Margin = new Thickness(mine ? 50 : 0, 0, mine ? 6 : 24, 10),
                HorizontalAlignment = mine ? HorizontalAlignment.Right : HorizontalAlignment.Left,
            }.Res(Border.BackgroundProperty, mine ? "Accent" : "Surface2");
            messages.Children.Add(bubble);
        }

        TextBlock Mine(string text)
        {
            var block = U.Text(text);
            block.Foreground = System.Windows.Media.Brushes.White;
            return block;
        }

        void Ask(string question)
        {
            question = question.Trim();
            if (question.Length == 0) return;
            Add(Mine(question), true);
            var reply = Advisor.Answer(state, question);

            var body = Markup(reply.Text);
            if (reply.Related.Count > 0)
            {
                body.Children.Add(U.Muted(reply.Id is null ? "Темы:" : "Смотрите также:", 12).Margin(0, 8));
                foreach (var related in reply.Related) body.Children.Add(U.Link(related, () => Ask(related)).Margin(0, 3));
            }
            Add(body, false);

            state.Chat.Add(new ChatMessage { Who = "me", Text = question });
            state.Chat.Add(new ChatMessage { Who = "bot", Text = reply.Text });
            if (state.Chat.Count > 30) state.Chat.RemoveRange(0, state.Chat.Count - 30);
            host.Save();
            scroll.ScrollToEnd();
        }

        var p = state.Profile;
        var about = p is not null
            ? $", учитывая ваш профиль ({string.Join(", ", p.Sports.Select(s => Engine.SportName(s).ToLowerInvariant()))}; цель — {Engine.GoalName(p.Goal).ToLowerInvariant()}) и журнал тренировок."
            : ". Заполните профиль, и ответы станут персональными.";
        Add(U.Stack(8,
            U.Text("Привет! Я отвечаю на вопросы о выносливости, VO2max, зонах, восстановлении и питании" + about),
            U.Muted("Я работаю локально по базе знаний, а не как нейросеть; это не медицинская консультация.", 12)), false);

        foreach (var message in state.Chat)
            Add(message.Who == "me" ? Mine(message.Text!) : Markup(message.Text!), message.Who == "me");
        scroll.Loaded += (_, _) => { if (state.Chat.Count > 0) scroll.ScrollToEnd(); };

        var input = U.Input("", "Например: «Какой пульс в зоне 2?»");
        void Send()
        {
            Ask(input.Text);
            input.Clear();
        }
        input.KeyDown += (_, e) => { if (e.Key == Key.Enter) { Send(); e.Handled = true; } };

        var suggestions = U.Wrap(8, Advisor.Suggestions.Select(q => (UIElement)U.Button(q, () => Ask(q), small: true)).ToArray());

        return U.Card(U.Stack(10,
            U.H2("AI-консультант"),
            scroll,
            suggestions,
            U.Columns(8, ("*", input), ("auto", U.Button("Спросить", Send, primary: true)))));
    }

    /* ---------- разметка ответов ---------- */
    internal static StackPanel Markup(string text)
    {
        var panel = new StackPanel();
        Grid? table = null;
        foreach (var line in text.Split('\n'))
        {
            if (line.StartsWith('|'))
            {
                var cells = line.Trim('|').Split('|');
                if (table is null)
                {
                    table = new Grid { Margin = new Thickness(0, 2, 0, 8), HorizontalAlignment = HorizontalAlignment.Left };
                    foreach (var _ in cells) table.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                    panel.Children.Add(table);
                }
                var header = table.RowDefinitions.Count == 0;
                table.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                for (var i = 0; i < Math.Min(cells.Length, table.ColumnDefinitions.Count); i++)
                {
                    var cell = U.Text(cells[i], 12.5, header ? "Muted" : "Text").Margin(0, 1, 16, 1);
                    Grid.SetRow(cell, table.RowDefinitions.Count - 1);
                    Grid.SetColumn(cell, i);
                    table.Children.Add(cell);
                }
                continue;
            }
            table = null;
            if (line.StartsWith("- "))
                panel.Children.Add(U.Columns(0, ("16", U.Text("•")), ("*", U.Rich(line[2..]))).Margin(0, 0, 0, 3));
            else if (line.StartsWith("~ "))
                panel.Children.Add(U.Muted(line[2..], 12).Margin(0, 0, 0, 6));
            else
                panel.Children.Add(U.Rich(line).Margin(0, 0, 0, 6));
        }
        return panel;
    }

    /* ---------- FAQ ---------- */
    private static Border FaqPanel(MainWindow host)
    {
        var view = host.View;
        var list = new StackPanel();

        void Draw()
        {
            list.Children.Clear();
            var q = view.FaqQuery.Trim().ToLowerInvariant();
            var items = Advisor.Faq.Where(e => (view.FaqCategory == "Все" || e.Category == view.FaqCategory)
                                               && (q.Length == 0 || e.Question.ToLowerInvariant().Contains(q) || e.Keywords.Any(k => k.Contains(q)))).ToList();
            if (items.Count == 0)
            {
                list.Children.Add(U.Muted("Ничего не найдено — задайте вопрос консультанту слева."));
                return;
            }
            foreach (var entry in items)
            {
                var header = U.Stack(1, U.Text(entry.Category.ToUpperInvariant(), 10, "Accent", true), U.Text(entry.Question, 13.5));
                header.MaxWidth = 420;
                var expander = new Expander { Header = header, Margin = new Thickness(0, 0, 0, 6) }.Res(Control.ForegroundProperty, "Text");
                expander.Expanded += (_, _) => expander.Content = Markup(entry.Answer(Advisor.BuildContext(host.State)));
                list.Children.Add(expander);
            }
        }

        var search = U.Input(view.FaqQuery, "Поиск по вопросам");
        search.TextChanged += (_, _) => { view.FaqQuery = search.Text; Draw(); };

        var categories = new WrapPanel();
        foreach (var category in Advisor.Categories.Prepend("Все"))
        {
            var chip = U.Chip(category, category == view.FaqCategory, clicked =>
            {
                view.FaqCategory = category;
                foreach (ToggleButton other in categories.Children) other.IsChecked = other == clicked;
                Draw();
            });
            categories.Children.Add(chip);
        }
        Draw();

        return U.Card(U.Stack(10, U.H2("Частые вопросы"), U.Field("Поиск", search), categories, list));
    }
}
