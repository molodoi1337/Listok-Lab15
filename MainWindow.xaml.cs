using System;
using System.ComponentModel;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using Microsoft.Win32;

namespace Listok;

public partial class MainWindow : Window
{
    private const string Filter = "Документ RTF (*.rtf)|*.rtf|Текст UTF-8 (*.txt)|*.txt";
    private string? path;
    private bool ready, dirty, syncing;

    public MainWindow()
    {
        InitializeComponent();
        RefreshLicense();
        SizeBox.ItemsSource = new[] { 8, 9, 10, 11, 12, 14, 16, 18, 20, 24, 28, 32, 36, 48, 72 };
        ready = true;
        Reset(new FlowDocument(), null);
    }

    private static TextRange Contents(FlowDocument doc) => new(doc.ContentStart, doc.ContentEnd);
    private static bool IsText(string file) => Path.GetExtension(file).Equals(".txt", StringComparison.OrdinalIgnoreCase);
    private static string PlainText(FlowDocument doc)
    {
        string text = Contents(doc).Text;
        return text.EndsWith("\r\n", StringComparison.Ordinal) ? text[..^2] : text;
    }

    private void Reset(FlowDocument doc, string? file)
    {
        ready = false;
        Editor.Document = doc;
        path = file;
        dirty = false;
        ready = true;
        RefreshStatus();
        SyncFormat();
        Editor.Focus();
    }

    private void RefreshStatus()
    {
        Title = (dirty ? "* " : "") + (Path.GetFileName(path) ?? "Новый документ") + " — Листок";
        State.Text = dirty ? "Есть изменения" : path == null ? "Новый документ" : "Сохранено";
        Count.Text = $"Символов: {PlainText(Editor.Document).Length}";
    }

    private void Changed(object sender, TextChangedEventArgs e)
    {
        if (!ready) return;
        dirty = true;
        RefreshStatus();
        SyncFormat();
    }

    private void SelectionMoved(object sender, RoutedEventArgs e)
    {
        if (ready) SyncFormat();
    }

    private void SyncFormat()
    {
        syncing = true;
        var selection = Editor.Selection;
        Bold.IsChecked = Equals(selection.GetPropertyValue(TextElement.FontWeightProperty), FontWeights.Bold);
        Italic.IsChecked = Equals(selection.GetPropertyValue(TextElement.FontStyleProperty), FontStyles.Italic);
        Underline.IsChecked = selection.GetPropertyValue(Inline.TextDecorationsProperty) is TextDecorationCollection marks
            && System.Linq.Enumerable.Any(marks, mark => mark.Location == TextDecorationLocation.Underline);
        SizeBox.SelectedItem = selection.GetPropertyValue(TextElement.FontSizeProperty) is double size
            ? (int)Math.Round(size * 0.75) : null;
        syncing = false;
    }

    private void ChangeSize(object sender, SelectionChangedEventArgs e)
    {
        if (!ready || syncing || SizeBox.SelectedItem is not int points) return;
        Editor.Selection.ApplyPropertyValue(TextElement.FontSizeProperty, points / 0.75);
        Editor.Focus();
    }

    private bool MayDiscard()
    {
        if (!dirty) return true;
        var answer = MessageBox.Show(this, "Сохранить изменения в документе?", "Листок",
            MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
        return answer == MessageBoxResult.No || (answer == MessageBoxResult.Yes && Save(false));
    }

    private void NewFile(object sender, ExecutedRoutedEventArgs e)
    {
        if (MayDiscard()) Reset(new FlowDocument(), null);
    }

    private void OpenFile(object sender, ExecutedRoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Filter = Filter };
        if (dialog.ShowDialog(this) != true || !MayDiscard()) return;
        try
        {
            var doc = new FlowDocument();
            if (IsText(dialog.FileName))
                Contents(doc).Text = File.ReadAllText(dialog.FileName, new UTF8Encoding(false, true));
            else
            {
                using var input = File.OpenRead(dialog.FileName);
                Contents(doc).Load(input, DataFormats.Rtf);
            }
            Reset(doc, dialog.FileName);
        }
        catch (Exception ex) { ShowError("открыть", ex); }
    }

    private bool Save(bool choosePath)
    {
        string? target = path;
        if (choosePath || target == null)
        {
            var dialog = new SaveFileDialog { Filter = Filter, FileName = Path.GetFileName(path) ?? "Документ",
                FilterIndex = path != null && IsText(path) ? 2 : 1, AddExtension = true };
            if (dialog.ShowDialog(this) != true) return false;
            target = dialog.FileName;
        }
        if (IsText(target) && MessageBox.Show(this, "В TXT сохранится только текст. Продолжить?",
            "Сохранение в TXT", MessageBoxButton.OKCancel, MessageBoxImage.Information) != MessageBoxResult.OK)
            return false;
        string temp = Path.Combine(Path.GetDirectoryName(target)!, Path.GetRandomFileName());
        try
        {
            using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write))
            {
                if (IsText(target)) output.Write(Encoding.UTF8.GetBytes(PlainText(Editor.Document)));
                else Contents(Editor.Document).Save(output, DataFormats.Rtf);
            }
            File.Move(temp, target, true);
            path = target;
            dirty = false;
            RefreshStatus();
            return true;
        }
        catch (Exception ex) { ShowError("сохранить", ex); return false; }
        finally { try { File.Delete(temp); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
    }

    private void ShowError(string action, Exception ex) => MessageBox.Show(this,
        $"Не удалось {action} файл.\n{ex.Message}", "Листок", MessageBoxButton.OK, MessageBoxImage.Error);
    private void SaveFile(object sender, ExecutedRoutedEventArgs e) => Save(false);
    private void SaveAsFile(object sender, ExecutedRoutedEventArgs e) => Save(true);
    private void OnClosing(object? sender, CancelEventArgs e) => e.Cancel = !MayDiscard();
    private void Exit(object sender, RoutedEventArgs e) => Close();
}

