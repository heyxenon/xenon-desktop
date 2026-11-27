using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace Xenon;

// Question tells the person something in a small window over everything,
// such as why this screen can't be shared, with the answers to close it. The
// first answer has the focus and is the safe one, so Enter and Esc never give
// anything away.
sealed class Question : Window
{
    readonly TaskCompletionSource<int> answered = new();

    Question(string text, string[] answers)
    {
        Title = "xenon";
        SizeToContent = SizeToContent.WidthAndHeight;
        CanResize = false;
        Topmost = true;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right };
        for (var i = 0; i < answers.Length; i++)
        {
            var answer = i;
            var button = new Button { Content = answers[i], IsCancel = i == 0 };
            button.Click += (_, _) =>
            {
                answered.TrySetResult(answer);
                Close();
            };
            buttons.Children.Add(button);
        }
        Content = new StackPanel
        {
            Margin = new Thickness(24),
            Spacing = 16,
            MaxWidth = 420,
            Children = { new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap }, buttons },
        };
        Opened += (_, _) => buttons.Children[0].Focus();
        // Closed without an answer counts as the first, safe one.
        Closed += (_, _) => answered.TrySetResult(0);
    }

    // Ask shows the question and answers the index of the answer chosen; the
    // question can be taken down with the returned window's Close.
    public static (Task<int> Answer, Window Window) Ask(string text, params string[] answers)
    {
        var question = new Question(text, answers);
        question.Show();
        return (question.answered.Task, question);
    }
}
