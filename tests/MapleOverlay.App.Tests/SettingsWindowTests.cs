using System.Windows.Controls;
using MapleOverlay.App.Settings;

namespace MapleOverlay.App.Tests;

public class SettingsWindowTests
{
    [Fact]
    public void Loads_its_xaml_and_selects_the_first_page()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                var view = new TextBlock { Text = "module view" };
                var window = new SettingsWindow([new SettingsPage("First", view), new SettingsPage("Second", "text page")]);
                var list = (ListBox)window.FindName("PageList");

                Assert.Equal(2, list.Items.Count);
                Assert.Equal(0, list.SelectedIndex);
                Assert.Same(view, ((SettingsPage)list.SelectedItem).Content);
                window.Close();
            }
            catch (Exception ex)
            {
                failure = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        Assert.Null(failure);
    }
}
