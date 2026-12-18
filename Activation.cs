using System;
using System.IO;
using System.Management;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Windows;
using Microsoft.Win32;

namespace Listok;

public partial class MainWindow
{
    private static string Hardware()
    {
        string serial = "";
        try
        {
            using var searcher = new ManagementObjectSearcher("SELECT SerialNumber FROM Win32_BaseBoard");
            using var rows = searcher.Get();
            foreach (ManagementObject row in rows)
            {
                serial = row["SerialNumber"]?.ToString()?.Trim() ?? "";
                break;
            }
        }
        catch (Exception ex) when (ex is ManagementException or UnauthorizedAccessException
            or System.Runtime.InteropServices.COMException) { }
        // Some classroom VMs and OEM boards have no unique serial.
        var machine = Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Cryptography",
            "MachineGuid", null) as string;
        if (string.IsNullOrWhiteSpace(machine) && string.IsNullOrWhiteSpace(serial))
            throw new InvalidOperationException("Не удалось определить устройство.");
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(serial + "|" + machine)));
    }

    private bool RefreshLicense()
    {
        bool valid = false;
        try
        {
            if (File.Exists(SignedLicense.FileName))
                valid = JsonSerializer.Deserialize<SignedLicense>(
                    File.ReadAllText(SignedLicense.FileName))?.Valid(Hardware()) == true;
        }
        catch (Exception) { valid = false; }
        Edition.Header = valid ? "Листок Pro" : "Листок Free";
        ResetItem.IsEnabled = File.Exists(SignedLicense.FileName);
        return valid;
    }

    private async void Activate(object sender, RoutedEventArgs e)
    {
        string key = Microsoft.VisualBasic.Interaction.InputBox(
            "Введите ключ из окна сервера (XXXX-XXXX-XXXX)", "Активация Listok Pro").Trim().ToUpperInvariant();
        if (key.Length == 0) return;
        try
        {
            var id = Hardware();
            using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(6) };
            using var result = await client.PostAsJsonAsync(SignedLicense.Url + "/activate", new Activation(key, id));
            if (!result.IsSuccessStatusCode)
            {
                MessageBox.Show(this, result.StatusCode switch
                {
                    HttpStatusCode.Conflict => "Ключ привязан к другому ПК.",
                    HttpStatusCode.NotFound => "Ключ не найден.",
                    HttpStatusCode.BadRequest => "Проверьте формат ключа.",
                    _ => "Ошибка сервера."
                });
                return;
            }
            var license = await result.Content.ReadFromJsonAsync<SignedLicense>();
            if (license?.Valid(id) != true) throw new InvalidDataException("Недействительная лицензия.");
            File.WriteAllText(SignedLicense.FileName, JsonSerializer.Serialize(license));
            MessageBox.Show(this, RefreshLicense() ? "Listok Pro активирован. Экспорт доступен в меню Файл."
                : "Не удалось проверить сохранённую лицензию.");
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException)
        { MessageBox.Show(this, "Сервер недоступен. Запустите Server и повторите попытку."); }
        catch (Exception ex) { MessageBox.Show(this, ex.Message); }
    }

    private void ResetLicense(object sender, RoutedEventArgs e)
    {
        if (MessageBox.Show(this, "Удалить локальную лицензию? Для возврата Pro понадобится ключ. Привязка сохранится.",
            "Listok", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
        try { File.Delete(SignedLicense.FileName); RefreshLicense(); }
        catch (Exception ex) { MessageBox.Show(this, ex.Message); }
    }

    private void ExportHtml(object sender, RoutedEventArgs e)
    {
        if (!RefreshLicense())
        {
            MessageBox.Show(this, "Для экспорта откройте «Листок Free» → «Активировать Pro».");
            return;
        }
        var dialog = new SaveFileDialog { Filter = "HTML (*.html)|*.html", FileName = "Listok.html" };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            File.WriteAllText(dialog.FileName, "<!doctype html><meta charset=utf-8><title>Листок</title>" +
                "<pre style='white-space:pre-wrap;font:18px/1.6 sans-serif;max-width:70ch;margin:3em auto'>" +
                WebUtility.HtmlEncode(PlainText(Editor.Document)) + "</pre>");
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message); }
    }
}
