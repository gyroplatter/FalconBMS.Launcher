using System;
using System.Windows;
using System.Windows.Documents;

namespace FalconBMS.Launcher.Views;

public partial class DuplicateMappingWindow : Window
{
    public DuplicateMappingWindow(string summary)
    {
        InitializeComponent();

        // Keep the window within the available screen working area
        MaxHeight = Math.Min(MaxHeight, SystemParameters.WorkArea.Height);

        string[] lines = summary.Split('\n');

        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i].TrimEnd('\r');

            if (line.StartsWith("Loaded: ", StringComparison.Ordinal))
            {
                MappingMessagesTextBlock.Inlines.Add(
                    new Run("Loaded: ") { FontWeight = FontWeights.Bold });

                MappingMessagesTextBlock.Inlines.Add(
                    new Run(line.Substring("Loaded: ".Length)));
            }
            else if (line.StartsWith("Skipped: ", StringComparison.Ordinal))
            {
                MappingMessagesTextBlock.Inlines.Add(
                    new Run("Skipped: ") { FontWeight = FontWeights.Bold });

                MappingMessagesTextBlock.Inlines.Add(
                    new Run(line.Substring("Skipped: ".Length)));
            }
            else
            {
                MappingMessagesTextBlock.Inlines.Add(new Run(line));
            }

            if (i < lines.Length - 1)
                MappingMessagesTextBlock.Inlines.Add(new LineBreak());
        }
    }

    private void ContinueButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        DialogResult = true;
    }
}