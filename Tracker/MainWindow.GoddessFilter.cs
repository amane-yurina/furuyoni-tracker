using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Furuyoni;

public partial class MainWindow
{
    readonly List<int> selectedGoddesses = new(3);

    bool MatchesGoddesses(Game game)
    {
        if (selectedGoddesses.Count == 0) return true;
        if (!game.Confirmed) return false;
        var ids = game.MyCandidates.Split(',').Select(token =>
            int.TryParse(token,out int id) && id is > 0 and < 400 ? id % 100 : 0);
        return selectedGoddesses.All(ids.Contains);
    }

    void RefreshPortraits()
    {
        var brushes = new PortraitBrushes(images);
        Resources[nameof(PortraitBrushes)] = brushes;
        if (GoddessFilters.Children.Count == 0)
        {
            for (int id=0; id<=26; id++)
            {
                var button = new ToggleButton { Tag=id, Style=(Style)FindResource("GoddessFilterButton") };
                button.Click += GoddessClicked;
                GoddessFilters.Children.Add(button);
            }
        }
        foreach (ToggleButton button in GoddessFilters.Children)
        {
            int id = (int)button.Tag;
            string name = id == 0 ? L.T("all") : Names.Display(id.ToString());
            button.ToolTip = name;
            AutomationProperties.SetName(button,name);
            if (id == 0)
            {
                button.Content = "ALL";
                button.FontWeight = FontWeights.Bold;
            }
            else
            {
                button.Content = new Ellipse { Width=28, Height=28, Fill=brushes.Find(id) };
            }
        }
        SyncGoddessButtons();
    }

    void GoddessClicked(object sender,RoutedEventArgs e)
    {
        int id = (int)((ToggleButton)sender).Tag;
        if (id == 0) selectedGoddesses.Clear();
        else if (!selectedGoddesses.Remove(id))
        {
            if (selectedGoddesses.Count == 3) selectedGoddesses.RemoveAt(0);
            selectedGoddesses.Add(id);
        }
        SyncGoddessButtons();
        UpdateFilter();
    }

    void SyncGoddessButtons()
    {
        foreach (ToggleButton button in GoddessFilters.Children)
        {
            int id = (int)button.Tag;
            button.IsChecked = id == 0 ? selectedGoddesses.Count == 0 : selectedGoddesses.Contains(id);
            if (button.Content is Ellipse portrait)
            {
                bool dim = selectedGoddesses.Count > 0 && button.IsChecked != true;
                portrait.Opacity = dim ? 0.45 : 1;
                if (dim) button.Background = Brushes.Black;
                else button.ClearValue(ToggleButton.BackgroundProperty);
            }
        }
    }
}
