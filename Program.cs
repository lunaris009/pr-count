using System.Diagnostics;
using System.Drawing.Imaging;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;

namespace FortnitePRTracker;

internal static class Program
{
    [STAThread]
    static void Main()
    {
        ApplicationConfiguration.Initialize();
        try { Application.Run(new MainForm()); }
        catch (Exception ex)
        {
            MessageBox.Show("Nie udało się uruchomić programu:\n" + ex.Message,
                "Fortnite PR Tracker", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}

public sealed class AppConfig
{
    public CaptureRegion CaptureRegion { get; set; } = new();
    public int PollIntervalMs { get; set; } = 500;
    public int EventCooldownSeconds { get; set; } = 4;
    public int NicknameCooldownSeconds { get; set; } = 25;
    public int NotificationSeconds { get; set; } = 5;
    public string EventRegex { get; set; } = @"(?i)\b(?:eliminated|elimination)\b\s*[:\-]?\s*(.+)$";
    public string PrUrlTemplate { get; set; } = "";
    public string PrJsonPath { get; set; } = "pr";
    public string ApiKeyHeader { get; set; } = "";
    public string ApiKeyValue { get; set; } = "";
}
public sealed class CaptureRegion
{
    public int Left { get; set; } = 1450;
    public int Top { get; set; } = 760;
    public int Width { get; set; } = 440;
    public int Height { get; set; } = 250;
}

public sealed class MainForm : Form
{
    readonly string configPath = Path.Combine(AppContext.BaseDirectory, "config.json");
    readonly HttpClient http = new() { Timeout = TimeSpan.FromSeconds(7) };
    AppConfig config = new();
    OcrEngine? ocr;
    System.Windows.Forms.Timer timer = new() { Interval = 500 };
    OverlayForm overlay = new();
    Label status = new(), last = new();
    Button start = new(), stop = new();
    bool running, busy;
    string lastText = "";
    DateTime lastEvent = DateTime.MinValue;
    readonly Dictionary<string, DateTime> nickTimes = new(StringComparer.OrdinalIgnoreCase);
    Regex eventPattern = new(@"(?i)\b(?:eliminated|elimination)\b\s*[:\-]?\s*(.+)$");

    public MainForm()
    {
        Text = "Fortnite PR Tracker";
        Width = 510; Height = 290; FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false; StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.FromArgb(25, 29, 38); ForeColor = Color.White;
        LoadConfig();
        eventPattern = new Regex(config.EventRegex, RegexOptions.Compiled);
        BuildUi();
        timer.Interval = Math.Clamp(config.PollIntervalMs, 200, 3000);
        timer.Tick += async (_, _) => await ScanOnce();
        Shown += (_, _) => InitializeOcr();
        FormClosing += (_, _) => { timer.Stop(); overlay.Close(); http.Dispose(); };
    }

    void BuildUi()
    {
        var heading = new Label { Text = "FORTNITE PR TRACKER", Font = new Font("Segoe UI", 17, FontStyle.Bold),
            ForeColor = Color.White, AutoSize = true, Left = 22, Top = 18 };
        var sub = new Label { Text = "Zewnętrzne przechwytywanie ekranu • Windows 11 x64",
            ForeColor = Color.LightGray, AutoSize = true, Left = 24, Top = 55 };
        status = new Label { Text = "Inicjalizacja OCR…", Left = 24, Top = 95, Width = 450, Height = 38,
            ForeColor = Color.Gainsboro };
        last = new Label { Text = "Ostatnia eliminacja: —", Left = 24, Top = 137, Width = 450, Height = 42,
            ForeColor = Color.White, Font = new Font("Segoe UI", 10, FontStyle.Bold) };
        start = new Button { Text = "START", Left = 24, Top = 195, Width = 120, Height = 34,
            FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(40, 130, 85), ForeColor = Color.White };
        stop = new Button { Text = "STOP", Left = 154, Top = 195, Width = 120, Height = 34,
            FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(75, 80, 90), ForeColor = Color.White, Enabled = false };
        var cfg = new Button { Text = "OTWÓRZ CONFIG", Left = 284, Top = 195, Width = 160, Height = 34,
            FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(55, 65, 80), ForeColor = Color.White };
        start.Click += (_, _) => StartMonitoring();
        stop.Click += (_, _) => StopMonitoring();
        cfg.Click += (_, _) => OpenConfig();
        Controls.AddRange([heading, sub, status, last, start, stop, cfg]);
    }

    void LoadConfig()
    {
        if (!File.Exists(configPath))
            File.WriteAllText(configPath, JsonSerializer.Serialize(config, new JsonSerializerOptions { WriteIndented = true }));
        try { config = JsonSerializer.Deserialize<AppConfig>(File.ReadAllText(configPath)) ?? new AppConfig(); }
        catch (Exception ex) { throw new InvalidOperationException("Nie można odczytać config.json: " + ex.Message); }
    }

    async void InitializeOcr()
    {
        try
        {
            ocr = OcrEngine.TryCreateFromUserProfileLanguages();
            if (ocr == null)
            {
                status.Text = "Brak pakietu językowego OCR Windows. Dodaj język obsługujący OCR w Ustawieniach.";
                return;
            }
            status.Text = "OCR gotowy. Ustaw obszar w config.json i naciśnij START.";
        }
        catch (Exception ex) { status.Text = "Błąd inicjalizacji OCR: " + ex.Message; }
        await Task.CompletedTask;
    }

    void StartMonitoring()
    {
        if (ocr == null) { MessageBox.Show("Silnik Windows OCR nie jest dostępny. Sprawdź pakiety językowe Windows."); return; }
        try
        {
            LoadConfig();
            eventPattern = new Regex(config.EventRegex, RegexOptions.Compiled);
            timer.Interval = Math.Clamp(config.PollIntervalMs, 200, 3000);
            timer.Start(); running = true; start.Enabled = false; stop.Enabled = true;
            status.Text = "Aktywne — obserwuję wybrany fragment ekranu.";
        }
        catch (Exception ex) { MessageBox.Show(ex.Message, "Konfiguracja"); }
    }

    void StopMonitoring()
    {
        timer.Stop(); running = false; start.Enabled = true; stop.Enabled = false;
        status.Text = "Monitorowanie zatrzymane.";
    }

    async Task ScanOnce()
    {
        if (!running || busy || ocr == null) return;
        busy = true;
        try
        {
            var r = config.CaptureRegion;
            if (r.Width < 1 || r.Height < 1) throw new InvalidOperationException("Nieprawidłowy obszar OCR.");
            using var bmp = new Bitmap(r.Width, r.Height);
            using (var g = Graphics.FromImage(bmp))
                g.CopyFromScreen(r.Left, r.Top, 0, 0, bmp.Size, CopyPixelOperation.SourceCopy);
            using var ms = new MemoryStream();
            bmp.Save(ms, ImageFormat.Png);
            var bytes = ms.ToArray();

            using var stream = new InMemoryRandomAccessStream();
            using (var writer = new DataWriter(stream))
            {
                writer.WriteBytes(bytes);
                await writer.StoreAsync();
                await writer.FlushAsync();
                writer.DetachStream();
            }
            stream.Seek(0);
            var decoder = await BitmapDecoder.CreateAsync(stream);
            var softwareBitmap = await decoder.GetSoftwareBitmapAsync();
            var result = await ocr.RecognizeAsync(softwareBitmap);
            var text = Regex.Replace(result.Text ?? "", @"\s+", " ").Trim();
            if (text.Length > 0 && text != lastText)
            {
                var match = eventPattern.Match(text);
                if (match.Success)
                {
                    var nick = CleanNickname(match.Groups[1].Value);
                    var now = DateTime.UtcNow;
                    if (nick != null && (now - lastEvent).TotalSeconds >= config.EventCooldownSeconds &&
                        (!nickTimes.TryGetValue(nick, out var prev) || (now - prev).TotalSeconds >= config.NicknameCooldownSeconds))
                    {
                        lastEvent = now; nickTimes[nick] = now;
                        _ = HandleElimination(nick);
                    }
                }
            }
            lastText = text;
            softwareBitmap.Dispose();
        }
        catch (Exception ex) { status.Text = "Błąd przechwytywania/OCR: " + ex.Message; }
        finally { busy = false; }
    }

    static string? CleanNickname(string value)
    {
        var nick = Regex.Replace(value.Trim(), @"^[\s:|>\-_\[\](){}]+|[\s:|>\-_\[\](){}]+$", "");
        nick = Regex.Replace(nick, @"\s+", " ").Trim('·', '•', '|', '¦', '—', '–', '-', '_', '=', '+', '.', ',', ';', ':', '!');
        if (nick.Length is < 2 or > 32 || !Regex.IsMatch(nick, @"[A-Za-z0-9_]")) return null;
        if (new[] { "eliminated", "elimination", "you", "knocked" }.Contains(nick, StringComparer.OrdinalIgnoreCase)) return null;
        return nick;
    }

    async Task HandleElimination(string nickname)
    {
        string pr = await FetchPr(nickname);
        if (IsDisposed) return;
        BeginInvoke(() =>
        {
            last.Text = $"Ostatnia eliminacja: {nickname} | PR: {pr}";
            overlay.ShowResult(nickname, pr, config.NotificationSeconds);
        });
    }

    async Task<string> FetchPr(string nickname)
    {
        if (string.IsNullOrWhiteSpace(config.PrUrlTemplate)) return "brak źródła PR";
        try
        {
            var url = config.PrUrlTemplate.Replace("{nickname}", Uri.EscapeDataString(nickname));
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            if (!string.IsNullOrWhiteSpace(config.ApiKeyHeader) && !string.IsNullOrWhiteSpace(config.ApiKeyValue))
                request.Headers.TryAddWithoutValidation(config.ApiKeyHeader, config.ApiKeyValue);
            using var response = await http.SendAsync(request);
            if (response.StatusCode == HttpStatusCode.NotFound) return "brak danych";
            if (response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized) return "brak dostępu";
            response.EnsureSuccessStatusCode();
            using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            JsonElement current = doc.RootElement;
            foreach (var part in config.PrJsonPath.Split('.', StringSplitOptions.RemoveEmptyEntries))
            {
                if (current.ValueKind == JsonValueKind.Object && current.TryGetProperty(part, out var next)) current = next;
                else if (current.ValueKind == JsonValueKind.Array && int.TryParse(part, out int index) && index < current.GetArrayLength()) current = current[index];
                else return "brak danych / ukryte statystyki";
            }
            return current.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined ? "brak danych / ukryte statystyki" :
                current.ToString();
        }
        catch (TaskCanceledException) { return "timeout"; }
        catch (HttpRequestException ex) { return "błąd połączenia/HTTP"; }
        catch (Exception) { return "błędna odpowiedź API"; }
    }

    void OpenConfig()
    {
        try
        {
            if (!File.Exists(configPath)) LoadConfig();
            Process.Start(new ProcessStartInfo(configPath) { UseShellExecute = true });
        }
        catch (Exception ex) { MessageBox.Show("Nie można otworzyć config.json: " + ex.Message); }
    }
}

public sealed class OverlayForm : Form
{
    readonly Label text = new();
    System.Windows.Forms.Timer hideTimer = new();
    public OverlayForm()
    {
        FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; TopMost = true;
        BackColor = Color.FromArgb(20, 23, 30); Opacity = 0.94; AutoSize = true;
        text.AutoSize = true; text.Padding = new Padding(18); text.ForeColor = Color.White;
        text.Font = new Font("Segoe UI", 15, FontStyle.Bold);
        Controls.Add(text);
        hideTimer.Tick += (_, _) => { hideTimer.Stop(); Hide(); };
    }
    public void ShowResult(string nick, string pr, int seconds)
    {
        text.Text = $"ELIMINACJA\n{nick}\nPOWER RANKING: {pr}";
        Location = new Point(Math.Max(10, Screen.PrimaryScreen!.WorkingArea.Right - 390),
            Math.Max(10, Screen.PrimaryScreen.WorkingArea.Bottom - 170));
        Show(); BringToFront(); hideTimer.Stop(); hideTimer.Interval = Math.Clamp(seconds, 1, 30) * 1000; hideTimer.Start();
    }
}
