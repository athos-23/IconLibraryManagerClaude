using System.Windows;

namespace IconLibraryManager.Views;

public partial class InputDialog : Window
{
    public InputDialog(Window owner, string title, string name, string? description)
    {
        InitializeComponent();
        Owner = owner;
        Title = title;
        NameBox.Text = name;
        DescriptionBox.Text = description ?? "";
        if (description is null) DescriptionPanel.Visibility = Visibility.Collapsed;
        Loaded += (_, _) => { NameBox.Focus(); NameBox.SelectAll(); };
    }

    public string EnteredName => NameBox.Text.Trim();
    public string EnteredDescription => DescriptionBox.Text.Trim();

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        if (EnteredName.Length == 0) MessageBox.Show(this, "Inserisci un nome.");
        else DialogResult = true;
    }
}
