using System.Text.Json;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;

namespace Xenon;

// AddDevice adds a device that has no browser, such as a watch, by the code it shows.
static class AddDevice
{
    // Newer devices show eight digits, older ones six.
    static readonly int[] CodeLengths = [6, 8];

    public static void Ask(Window owner, Bind xenon)
    {
        var code = new TextBox { MaxLength = CodeLengths.Max(), PlaceholderText = Words.Devices.AddCode };
        AutomationProperties.SetName(code, Words.Devices.AddCode);
        var refused = new TextBlock { Classes = { "fail" }, TextWrapping = TextWrapping.Wrap, IsVisible = false };
        var cancel = new Button { Content = Words.Common.Cancel, IsCancel = true };
        var add = new Button { Content = Words.Devices.Add, Classes = { "accent" }, IsDefault = true, IsEnabled = false };
        var about = new StackPanel { Spacing = 8, Children = { Dialog.Text(Words.Devices.AddHow), code, refused } };
        var dialog = new Dialog(Words.Devices.AddTitle, about, cancel, add);
        code.TextChanged += (_, _) =>
        {
            var digits = new string((code.Text ?? "").Where(char.IsAsciiDigit).ToArray());
            if (digits != code.Text)
            {
                code.Text = digits;
                code.CaretIndex = digits.Length;
            }
            add.IsEnabled = CodeLengths.Contains(digits.Length);
        };
        cancel.Click += (_, _) => dialog.Close();
        // The device added shows up in the list once it joins.
        add.Click += async (_, _) =>
        {
            var typed = code.Text;
            add.IsEnabled = false;
            add.Content = Words.Devices.Adding;
            refused.IsVisible = false;
            try
            {
                await xenon.CallAsync<JsonElement>("devices.add", new { code = typed });
                dialog.Close();
            }
            catch (InvalidOperationException failure)
            {
                refused.Text = failure.Message;
                refused.IsVisible = true;
                add.IsEnabled = true;
                add.Content = Words.Devices.Add;
            }
        };
        dialog.Opened += (_, _) => code.Focus();
        _ = dialog.ShowDialog(owner);
    }
}
