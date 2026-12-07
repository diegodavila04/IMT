using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Imt.Core;

namespace Imt;

/// Google-style language list: search box, "Recientes", then every language.
static class LanguagePicker
{
    public static void Show(FrameworkElement anchor, IReadOnlyList<string> recent, bool withDetect, Action<string> picked, Action closed)
    {
        var search = new TextBox { Margin = new Thickness(8, 8, 8, 4), Padding = new Thickness(4, 3, 4, 3) };
        AutomationProperties.SetName(search, "Buscar idioma");
        DockPanel.SetDock(search, Dock.Top);
        var list = new ListBox { MaxHeight = 340, MinWidth = 260, BorderThickness = new Thickness(0) };
        AutomationProperties.SetName(list, "Idiomas");
        var popup = new Popup
        {
            PlacementTarget = anchor,
            Placement = PlacementMode.Top,
            StaysOpen = false,
            AllowsTransparency = true,
            Child = new Border
            {
                Background = Brushes.White,
                BorderBrush = new SolidColorBrush(Color.FromRgb(0xDA, 0xDC, 0xE0)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(0, 0, 0, 6),
                Child = new DockPanel { Children = { search, list } },
            },
        };

        void Header(string text) => list.Items.Add(new ListBoxItem { Content = text, IsEnabled = false, FontWeight = FontWeights.SemiBold, FontSize = 11 });
        void Fill()
        {
            list.Items.Clear();
            var query = search.Text.Trim();
            if (query.Length == 0)
            {
                if (withDetect) list.Items.Add(Languages.Detect);
                Header("Recientes");
                foreach (var language in recent) list.Items.Add(language);
                Header("Todos los idiomas");
            }
            foreach (var language in Languages.All.Where(l => Languages.Matches(l, query))) list.Items.Add(language);
        }
        void Pick(object? item)
        {
            if (item is not string language) return;
            popup.IsOpen = false;
            picked(language);
        }

        search.TextChanged += (_, _) => Fill();
        search.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) { Pick(list.Items.OfType<string>().FirstOrDefault()); e.Handled = true; }
            else if (e.Key == Key.Down && list.Items.OfType<string>().FirstOrDefault() is { } first)
            {
                list.SelectedItem = first;
                (list.ItemContainerGenerator.ContainerFromItem(first) as ListBoxItem)?.Focus();
                e.Handled = true;
            }
        };
        list.PreviewKeyDown += (_, e) => { if (e.Key == Key.Enter) { Pick(list.SelectedItem); e.Handled = true; } };
        list.MouseLeftButtonUp += (_, e) =>
        {
            if (ItemsControl.ContainerFromElement(list, (DependencyObject)e.OriginalSource) is ListBoxItem { Content: string language }) Pick(language);
        };
        popup.PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { popup.IsOpen = false; e.Handled = true; } };
        popup.Opened += (_, _) => search.Focus();
        popup.Closed += (_, _) => closed();
        Fill();
        popup.IsOpen = true;
    }
}
