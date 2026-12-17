using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Threading.Tasks;
using System.Text;
using System.Text.RegularExpressions;
using System.Net.Http;
using System.Reflection;

namespace ScarletVanguard;
public partial class MainWindow : Window
{
    readonly string settings = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ScarletVanguard", "wpf-settings.txt");
    readonly string legacyGameDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ScarletVanguard", "launcher-game-dir.txt");
    string repo = "", game = "";
    bool loadingSettings;
    public MainWindow() { InitializeComponent(); }

    void WindowLoaded(object sender, RoutedEventArgs e)
    {
        repo = FindRepo();
        loadingSettings = true;
        GpuPicker.SelectedIndex = 0; GraphicsPicker.SelectedIndex = 0; PerformancePicker.SelectedIndex = 0; InputPicker.SelectedIndex = 0;
        LoadSettings(); SetImage(FindCover());
        loadingSettings = false;
        VersionText.Text = "v" + (Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "0.3.0") + " · 🇧🇷 Brasil";
        Root.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(260)));
    }
    string FindRepo()
    {
        var p = new DirectoryInfo(AppContext.BaseDirectory);
        // A portable package may be installed either in the project root or
        // in <package>\\bin.  The runtime itself is resolved independently
        // below; this method only finds the project assets and logs.
        if (Directory.Exists(Path.Combine(p.FullName, "scripts")) && Directory.Exists(Path.Combine(p.FullName, "src"))) return p.FullName;
        if (string.Equals(p.Name, "bin", StringComparison.OrdinalIgnoreCase) && p.Parent != null &&
            (Directory.Exists(Path.Combine(p.Parent.FullName, "scripts")) || Directory.Exists(Path.Combine(p.Parent.FullName, "runtime")))) return p.Parent.FullName;
        while (p != null)
        {
            var hasSourceRoot = Directory.Exists(Path.Combine(p.FullName, "scripts")) && Directory.Exists(Path.Combine(p.FullName, "src"));
            var hasPortableRoot = Directory.Exists(Path.Combine(p.FullName, "bin")) && Directory.Exists(Path.Combine(p.FullName, "runtime"));
            if (hasSourceRoot || hasPortableRoot) return p.FullName;
            p = p.Parent;
        }
        return Directory.GetCurrentDirectory();
    }
    string Runtime
    {
        get
        {
            // In the source checkout, root is the canonical setup. This
            // prevents a shortcut to bin from splitting cache/data state from
            // the launcher the user normally starts at the root.
            var canonical = Path.Combine(repo, "VanguardScarletX.exe");
            if (File.Exists(canonical)) return canonical;
            var sibling = Path.Combine(AppContext.BaseDirectory, "VanguardScarletX.exe");
            if (File.Exists(sibling)) return sibling;
            return Path.Combine(repo, "bin", "VanguardScarletX.exe");
        }
    }
    // NVIDIA-compatible runtime data ships with ScarletVanguard, never in an
    // external downloaded project's directory.
    string NvidiaBackendRoot => Path.Combine(Path.GetDirectoryName(Runtime)!, "runtime");
    string NvidiaBackend => Runtime;
    string NvidiaBackendCache => Path.Combine(NvidiaBackendRoot, "cache");
    string NvidiaBackendData => Path.Combine(NvidiaBackendRoot, "data");
    string NvidiaBackendMenu => Path.Combine(NvidiaBackendRoot, "config", "vanguard-nvidia.txt");
    string NvidiaBackendDlls => Path.Combine(NvidiaBackendRoot, "nvidia");
    string VodkaRoot
    {
        get
        {
            var packaged = Path.Combine(repo, "runtime", "vodka");
            if (File.Exists(Path.Combine(packaged, "vodka.exe"))) return packaged;
            var source = Path.Combine(repo, "src", "vodka");
            if (File.Exists(Path.Combine(source, "vodka.exe"))) return source;
            return packaged;
        }
    }
    string VodkaRuntime => Path.Combine(VodkaRoot, "vodka.exe");
    // Prefer the data tree beside the selected title when it already holds
    // saves. Older Scarlet/VODKA sessions wrote there, so starting the new
    // default profile must not silently create an empty second identity.
    string VodkaData
    {
        get
        {
            var titleData = Path.Combine(game, "data");
            return Directory.Exists(Path.Combine(titleData, "7952987A", "saves"))
                ? titleData
                : Path.Combine(VodkaRoot, "data");
        }
    }
    string VodkaCache
    {
        get
        {
            var titleCache = Path.Combine(game, "cache");
            return VodkaData.StartsWith(Path.Combine(game, "data"), StringComparison.OrdinalIgnoreCase)
                ? titleCache
                : Path.Combine(VodkaRoot, "cache");
        }
    }
    string LogDir => Path.Combine(repo, "measurements", "launcher");
    string GameExe => Path.Combine(game, "game_scarlett_master.exe");
    string PreloadMarker => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ScarletVanguard", UsesNvidiaBackend ? "preload-nvidia-backend.txt" : "preload-vanguardxport.txt");
    // Both NVIDIA profiles use the packaged runtime.  The descriptor-window
    // variant changes only the binding policy passed below; falling through to
    // the generic runtime used to silently discard that choice.
    bool UsesNvidiaBackend => Choice(GraphicsPicker) is "NVIDIA Compatibilidade" or "NVIDIA Janela de Descritores";
    bool UsesDescriptorWindow => Choice(GraphicsPicker) == "NVIDIA Janela de Descritores";
    bool UsesVodkaBackend => Choice(GraphicsPicker) == "Padrão estável";
    void LoadSettings()
    {
        try
        {
            if (File.Exists(settings))
            {
                foreach (var line in File.ReadAllLines(settings))
                {
                    var part = line.Split('=', 2);
                    if (part.Length != 2) continue;
                    if (part[0] == "game") game = part[1];
                    if (part[0] == "gpu") Select(GpuPicker, part[1]);
                    if (part[0] == "graphics")
                    {
                        // The old label selected a backend that is no longer
                        // shipped. Preserve a working session rather than
                        // leaving the selector on an unknown value.
                        var graphics = string.Equals(part[1], "NVIDIA Acontese Compat", StringComparison.OrdinalIgnoreCase)
                            ? "NVIDIA Compatibilidade"
                            : part[1];
                        // Generic profiles from earlier builds were all
                        // dispatched to VanguardXPort. Move those defaults to
                        // the packaged stable runtime, while preserving any
                        // explicitly selected NVIDIA or recovery profile.
                        if (graphics is "Compatibilidade" or "Equilibrado" or "Texturas") graphics = "Padrão estável";
                        Select(GraphicsPicker, graphics);
                    }
                    if (part[0] == "performance") Select(PerformancePicker, part[1]);
                    if (part[0] == "input") Select(InputPicker, part[1]);
                }
            }
            // Earlier launcher builds persisted the installation separately.  Keep
            // that valid selection when a settings migration left game= blank.
            if (string.IsNullOrWhiteSpace(game) && File.Exists(legacyGameDir))
            {
                var candidate = File.ReadAllText(legacyGameDir).Trim();
                if (File.Exists(Path.Combine(candidate, "game_scarlett_master.exe")))
                {
                    game = candidate;
                    SaveSettings();
                }
            }
        }
        catch { }
        GamePathText.Text = string.IsNullOrEmpty(game) ? "Nenhuma instalação selecionada" : game;
        RuntimeText.Text = UsesVodkaBackend
            ? (File.Exists(VodkaRuntime) ? "Padrão estável · VODKA" : "Runtime padrão ausente")
            : (File.Exists(Runtime) ? "Victory · VanguardXPort" : "Runtime ausente");
        GpuText.Text = "XInput, mouse e teclado disponíveis";
    }
    static void Select(System.Windows.Controls.ComboBox box, string value)
    {
        foreach (ComboBoxItem item in box.Items)
            if (string.Equals(item.Content?.ToString(), value, StringComparison.OrdinalIgnoreCase)) { box.SelectedItem = item; return; }
    }
    void SaveSettings()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(settings)!);
        File.WriteAllLines(settings, new[] { "game=" + game, "gpu=" + Choice(GpuPicker), "graphics=" + Choice(GraphicsPicker), "performance=" + Choice(PerformancePicker), "input=" + Choice(InputPicker) });
    }
    void SetImage(string? path)
    {
        var image = path;
        if (string.IsNullOrWhiteSpace(image) || !File.Exists(image)) image = Path.Combine(repo, "assets", "branding", "scarlet-vanguard-banner.png");
        if (File.Exists(image)) HeroImage.Source = new BitmapImage(new Uri(image, UriKind.Absolute));
        var selected = !string.IsNullOrWhiteSpace(path) && File.Exists(path);
        HeroTitle.Text = selected ? "Jogo\r\nselecionado" : "Seu Xbox Series,\r\nno Windows.";
        HeroCopy.Text = selected ? "A arte foi carregada da instalação. Ajuste a sessão antes de iniciar." : "Escolha uma instalação para verificar os arquivos, ajustar a sessão e iniciar.";
        StateTitle.Text = selected ? "INSTALAÇÃO CARREGADA" : "PRONTO PARA CONFIGURAR";
    }
    void BrowseClick(object sender, RoutedEventArgs e)
    {
        using var dialog = new System.Windows.Forms.FolderBrowserDialog { Description = "Selecione a pasta com game_scarlett_master.exe", ShowNewFolderButton = false };
        if (dialog.ShowDialog() != System.Windows.Forms.DialogResult.OK) return;
        var exe = Path.Combine(dialog.SelectedPath, "game_scarlett_master.exe");
        if (!File.Exists(exe)) { System.Windows.MessageBox.Show("Essa pasta não contém game_scarlett_master.exe.", "Scarlet Vanguard"); return; }
        game = dialog.SelectedPath; SaveSettings();
        GamePathText.Text = game; SetImage(FindCover()); StatusText.Text = "Instalação verificada. O perfil será aplicado somente ao iniciar.";
    }
    string? FindCover()
    {
        foreach (var name in new[] { "xbs_splash.png", "splash.png", "cover.png", "logo.png", "cover.jpg" }) { var p = Path.Combine(game, name); if (File.Exists(p)) return p; }
        return null;
    }
    void SettingChanged(object sender, SelectionChangedEventArgs e) { if (IsLoaded && !loadingSettings) { SaveSettings(); StatusText.Text = "Configuração salva para a próxima sessão."; } }
    string Choice(System.Windows.Controls.ComboBox box) => (box.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "";
    void NavigateClick(object sender, RoutedEventArgs e)
    {
        var page = (sender as System.Windows.Controls.Button)?.Tag?.ToString() ?? "Home";
        HomePage.Visibility = page == "Home" ? Visibility.Visible : Visibility.Collapsed;
        SetupPage.Visibility = page is "Graphics" or "Performance" or "Controls" ? Visibility.Visible : Visibility.Collapsed;
        DiagnosticsPage.Visibility = page == "Diagnostics" ? Visibility.Visible : Visibility.Collapsed;
        if (page == "Diagnostics") RefreshDiagnostics();
        if (page is "Graphics" or "Performance" or "Controls") BuildSetup(page);
    }
    void BuildSetup(string page)
    {
        SetupOptions.Children.Clear();
        if (page == "Graphics")
        {
            SetupEyebrow.Text = "CONFIGURAÇÃO DE IMAGEM"; SetupTitle.Text = "Gráficos e adaptador";
            SetupCopy.Text = "O perfil é aplicado ao iniciar o runtime. Ele não altera os arquivos originais do jogo.";
            AddChoice("GPU ativa", new[] { "NVIDIA", "AMD", "Automático" }, GpuPicker);
            AddChoice("Perfil de renderização", new[] { "Padrão estável", "Compatibilidade", "Equilibrado", "Texturas", "NVIDIA Compatibilidade", "NVIDIA Janela de Descritores", "DX12 Recuperação (experimental)" }, GraphicsPicker);
            SetupHint.Text = UsesVodkaBackend
                ? (File.Exists(VodkaRuntime)
                    ? "Padrão estável inicia o runtime VODKA empacotado, com cache e dados próprios. Nenhum arquivo do jogo é alterado."
                    : "O runtime padrão não foi encontrado. Reinstale o pacote do Scarlet Vanguard.")
                : File.Exists(NvidiaBackend)
                    ? "NVIDIA Compatibilidade inicia o runtime empacotado do ScarletVanguard, preservando o cache local e sem abrir outro launcher. Nenhum arquivo do jogo é alterado."
                    : "O runtime VanguardScarletX não foi encontrado em bin. Instale o pacote do ScarletVanguard.";
        }
        else if (page == "Performance")
        {
            SetupEyebrow.Text = "CONFIGURAÇÃO DE EXECUÇÃO"; SetupTitle.Text = "Preload e estabilidade";
            SetupCopy.Text = "Preload reduz compilação durante a sessão e, no perfil NVIDIA, pode alocar somente os níveis de textura que o jogo mantém residentes. Não remove incompatibilidades de shader ainda não traduzidas.";
            AddChoice("Política de compilação", new[] { "Estável", "Preload" }, PerformancePicker);
            SetupHint.Text = "Estável conserva a alocação completa de texturas. Preload prepara shaders/PSOs e usa níveis sob demanda quando a placa suportar D3D12 Tiled Resources Tier 2; FPS ilimitado continua ativo no runtime.";
        }
        else
        {
            SetupEyebrow.Text = "ENTRADAS E RUNTIME"; SetupTitle.Text = "Controles e menu F1";
            SetupCopy.Text = "Mapeamento atual: WASD (movimento), IJKL (câmera), Enter (A), Backspace (B), X/Y, Q/E, Z/C e setas. As opções abaixo espelham escolhas seguras do menu F1 e passam a valer no próximo início.";
            AddChoice("Modo de gamepad", new[] { "Xbox + teclado", "Separados" }, InputPicker);
            AddRuntimeChoice("Taxa de quadros", "VICTORY_MENU_FPS", new[] { ("1000", "Ilimitado"), ("120", "120 FPS"), ("60", "60 FPS"), ("30", "30 FPS") }, "Sem limite artificial no runtime.");
            AddRuntimeChoice("Imagem do console", "VICTORY_MENU_RES", new[] { ("1080to1440", "1080p → 1440p"), ("1440", "1440p"), ("4k", "4K") }, "1080p → 1440p é o ponto de partida seguro para esta GPU.");
            AddRuntimeChoice("Indicador de FPS", "VICTORY_FPS_LINE", new[] { ("1", "Mostrar"), ("0", "Ocultar") }, "Aplica imediatamente dentro do runtime quando disponível.");
            AddRuntimeChoice("Painel de estatísticas", "VICTORY_PANEL", new[] { ("0", "Oculto"), ("1", "F3") }, "Use F3 durante a sessão para alternar o painel.");
            AddRuntimeChoice("Iluminação estimada", "VICTORY_AMBIENT", new[] { ("0.8", "Equilibrada"), ("1", "Mais clara"), ("0.5", "Mais escura"), ("", "Desligada") }, "Fallback de iluminação para shaders ainda não traduzidos.");
            AddRuntimeChoice("Reflexos estimados", "VICTORY_AMBIENT_SPECULAR", new[] { ("1", "Ativos"), ("", "Desligados") }, "Mantém um fallback visual para superfícies especulares.");
            AddRuntimeChoice("Neblina", "VICTORY_AMBIENT_AIR", new[] { ("1.5", "Equilibrada"), ("1", "Baixa"), ("2", "Alta"), ("", "Sem limite") }, "Ajuste visual; não cria memória compartilhada.");
            AddRuntimeChoice("Luz da água", "VICTORY_WATER_LIGHT", new[] { ("", "Compatível"), ("1", "Experimental") }, "Experimental pode produzir blocos verdes ou escuros em NVIDIA.");
            AddRuntimeChoice("Profundidade antecipada", "VICTORY_EARLY_DEPTH", new[] { ("1", "Ativa"), ("", "Desligada") }, "Normalmente reduz o trabalho de pixel.");
            AddRuntimeChoice("Views suaves", "VICTORY_SOFT_VIEWS", new[] { ("copies", "Ativas"), ("", "Desligadas") }, "Evita congelamentos quando descritores são atualizados.");
            AddRuntimeChoice("Aguardar texturas", "VICTORY_TEXTURE_NO_WAIT", new[] { ("1", "Não aguardar"), ("", "Aguardar") }, "Não aguardar reduz pausas; texturas podem aparecer após alguns quadros.");
            SetupHint.Text = "A política de memória permanece protegida: o Scarlet mantém cópias canônicas em RAM, buffers pequenos em VRAM e uploads antecipados. F1 dentro do jogo continua disponível para os demais itens avançados.";
        }
    }
    void AddChoice(string label, string[] choices, System.Windows.Controls.ComboBox target)
    {
        var panel = new StackPanel { Margin = new Thickness(0, 0, 0, 20) };
        panel.Children.Add(new TextBlock { Text = label.ToUpperInvariant(), Foreground = System.Windows.Media.Brushes.White, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 9) });
        var row = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal };
        foreach (var value in choices)
        {
            var choice = value;
            var button = new System.Windows.Controls.Button { Content = choice, Margin = new Thickness(0, 0, 8, 0), MinWidth = 118 };
            button.Click += (_, _) => { Select(target, choice); SaveSettings(); StatusText.Text = "Configuração salva para a próxima sessão."; };
            row.Children.Add(button);
        }
        panel.Children.Add(row); SetupOptions.Children.Add(panel);
    }
    string RuntimeSetting(string key)
    {
        try
        {
            if (!File.Exists(NvidiaBackendMenu)) return "";
            foreach (var line in File.ReadAllLines(NvidiaBackendMenu).Reverse())
            {
                var at = line.IndexOf('=');
                if (at > 0 && string.Equals(line[..at].Trim(), key, StringComparison.OrdinalIgnoreCase)) return line[(at + 1)..];
            }
        }
        catch { }
        return "";
    }
    void SetRuntimeSetting(string key, string value)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(NvidiaBackendMenu)!);
        var lines = File.Exists(NvidiaBackendMenu) ? File.ReadAllLines(NvidiaBackendMenu).ToList() : new List<string>();
        var prefix = key + "=";
        var at = lines.FindIndex(line => line.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
        if (at >= 0) lines[at] = prefix + value; else lines.Add(prefix + value);
        File.WriteAllLines(NvidiaBackendMenu, lines);
        StatusText.Text = "Configuração F1 salva. Reinicie a sessão para aplicar.";
    }
    void AddRuntimeChoice(string label, string key, (string Value, string Text)[] values, string note)
    {
        var panel = new StackPanel { Margin = new Thickness(0, 0, 0, 20) };
        panel.Children.Add(new TextBlock { Text = label.ToUpperInvariant(), Foreground = System.Windows.Media.Brushes.White, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 4) });
        panel.Children.Add(new TextBlock { Text = note, Foreground = System.Windows.Media.Brushes.LightSlateGray, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) });
        var row = new WrapPanel();
        var current = RuntimeSetting(key);
        foreach (var option in values)
        {
            var selected = string.Equals(current, option.Value, StringComparison.OrdinalIgnoreCase);
            var button = new System.Windows.Controls.Button { Content = option.Text, Margin = new Thickness(0, 0, 8, 8), MinWidth = 108, Opacity = selected ? 1 : 0.78 };
            var saved = option.Value;
            button.Click += (_, _) => { SetRuntimeSetting(key, saved); BuildSetup("Controls"); };
            row.Children.Add(button);
        }
        panel.Children.Add(row); SetupOptions.Children.Add(panel);
    }
    void DiagnosticsClick(object sender, RoutedEventArgs e) => RefreshDiagnostics();
    async void UpdateClick(object sender, RoutedEventArgs e)
    {
        const string updateUrl = "https://github.com/vanguardsty999/scarletvanguard/raw/d92430b381f53d861f68cfd0b99427ab42beb346/bin/ScarletVanguard-Launcher.exe";
        var folder = Path.Combine(repo, "downloads");
        var destination = Path.Combine(folder, "ScarletVanguard-Launcher-update.exe");
        UpdateButton.IsEnabled = false; StatusText.Text = "Baixando atualização do launcher…";
        try
        {
            Directory.CreateDirectory(folder);
            using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(2) };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("ScarletVanguard-Updater/0.3");
            var data = await http.GetByteArrayAsync(updateUrl);
            if (data.Length < 4096 || data[0] != (byte)'M' || data[1] != (byte)'Z') throw new InvalidDataException("o pacote baixado não é um executável Windows válido");
            await File.WriteAllBytesAsync(destination, data);
            StatusText.Text = "Atualização baixada em downloads e iniciada: " + Math.Round(data.Length / 1024d / 1024d, 1) + " MB.";
            Process.Start(new ProcessStartInfo(destination) { WorkingDirectory = folder, UseShellExecute = true });
        }
        catch (Exception ex) { StatusText.Text = "Atualização não concluída: " + ex.Message; }
        finally { UpdateButton.IsEnabled = true; }
    }
    void RefreshDiagnostics()
    {
        var sb = new StringBuilder();
        var system32 = Environment.GetFolderPath(Environment.SpecialFolder.System);
        var cache = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "victory");
        sb.AppendLine("PC / WINDOWS");
        sb.AppendLine("  Sistema: " + Environment.OSVersion.VersionString + " · " + Environment.Is64BitOperatingSystem.ToString().ToUpperInvariant());
        sb.AppendLine("  CPU lógica: " + Environment.ProcessorCount + " | memória disponível ao processo: " + (Environment.WorkingSet / 1024 / 1024) + " MB");
        sb.AppendLine(); sb.AppendLine("DIRECTX / RUNTIME");
        sb.AppendLine("  d3d12.dll: " + Check(Path.Combine(system32, "d3d12.dll")));
        sb.AppendLine("  dxdiag.exe: " + Check(Path.Combine(system32, "dxdiag.exe")));
        sb.AppendLine("  Padrão estável: " + Check(VodkaRuntime));
        sb.AppendLine("  VanguardXPort: " + Check(Runtime));
        sb.AppendLine(); sb.AppendLine("ARQUIVOS DO JOGO");
        sb.AppendLine("  Executável: " + Check(GameExe));
        if (File.Exists(GameExe)) sb.AppendLine("  Tamanho do executável: " + Math.Round(new FileInfo(GameExe).Length / 1024d / 1024d, 1) + " MB");
        sb.AppendLine("  Instalação: " + (Directory.Exists(game) ? game : "não selecionada"));
        sb.AppendLine("  Cache Victory: " + (Directory.Exists(cache) ? cache : "ainda não criado"));
        sb.AppendLine(); sb.AppendLine("SHARES / PIPES");
        var shares = DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Network).Select(d => d.Name).ToArray();
        sb.AppendLine("  Shares de rede montados: " + (shares.Length == 0 ? "nenhum" : string.Join(", ", shares)));
        try { sb.AppendLine("  Pipes nomeados acessíveis: " + Directory.GetFiles(@"\\.\pipe\").Length); } catch { sb.AppendLine("  Pipes nomeados: protegidos pelo Windows (normal)"); }
        sb.AppendLine("  Logs do launcher: " + (Directory.Exists(LogDir) ? LogDir : "ainda não criados"));
        DiagnosticsText.Text = sb.ToString();
    }
    static string Check(string path) => File.Exists(path) ? "OK" : "ausente";
    async void PreloadClick(object sender, RoutedEventArgs e)
    {
        if (!Ready()) return;
        if (UsesVodkaBackend)
        {
            StatusText.Text = "O Padrão estável mantém cache próprio. Inicie uma sessão para o runtime preparar e reutilizar seus dados locais.";
            return;
        }
        // Host-PSO creation uses the same driver/compiler cache as gameplay.
        // Running warm beside the title makes both processes contend for that
        // cache and the GPU compiler, so it is neither a safe nor useful
        // speed-up while a session is active.
        if (Process.GetProcessesByName("VanguardScarletX").Any())
        {
            StatusText.Text = "Feche a sessão em execução antes do pré-carregamento de PSOs.";
            return;
        }
        PreloadButton.IsEnabled = false; PreloadProgress.Visibility = Visibility.Visible;
        PreloadProgress.IsIndeterminate = false; PreloadProgress.Value = 3;
        try
        {
            // The NVIDIA backend owns a distinct cache.  Prewarming the
            // bundled runtime would not help it and used to leave the useful
            // backend cold after the loading screen.  Shader translation is
            // CPU work; host-PSO creation is driver work, so keep its fan-out
            // bounded on NVIDIA.
            var backend = UsesNvidiaBackend;
            var dx12Recovery = Choice(GraphicsPicker) == "DX12 Recuperação (experimental)";
            // Translation is CPU work, whereas PSO creation invokes the
            // NVIDIA driver/compiler.  Giving both phases the same maximum
            // fan-out used to contend with the game and made a warm cache less
            // useful than it looked. Keep the driver phase deliberately small.
            var shaderJobs = backend ? Math.Clamp(Environment.ProcessorCount / 2, 2, 8) : Math.Clamp(Environment.ProcessorCount, 4, 16);
            var pipelineJobs = backend ? Math.Clamp(Environment.ProcessorCount / 4, 2, 4) : Math.Clamp(Environment.ProcessorCount / 2, 2, 8);
            var refreshPipelines = !PreloadIsCurrent();
            if (refreshPipelines)
            {
                StatusText.Text = "Traduzindo shaders para o cache local…";
                if (backend)
                    await RunNvidiaWithProgressAsync("shaders \"" + game + "\" --jobs " + shaderJobs, "nvidia-shaders", "Traduzindo shaders NVIDIA");
                else
                    await RunWithProgressAsync("shaders \"" + game + "\" --jobs " + shaderJobs, "victory-shaders", "Traduzindo shaders", dx12Recovery);
                SavePreloadMarker();
            }
            else StatusText.Text = "Cache de shaders válido: pulando varredura completa…";
            PreloadProgress.Value = 62;
            // The driver PSO cache is not portable across driver updates. If
            // the fingerprint changed, --again remakes only observed pipeline
            // keys, rather than silently trusting warm-done.txt from the old
            // driver. A current cache remains incremental and fast.
            var warmArgs = "warm --used --jobs " + pipelineJobs + (refreshPipelines ? " --again" : "");
            StatusText.Text = refreshPipelines ? "Recriando PSOs observados para o driver atual…" : "Aquecendo PSOs observados…";
            if (backend)
                await RunNvidiaWithProgressAsync(warmArgs, "nvidia-warm", "Construindo PSOs NVIDIA");
            else
                await RunWithProgressAsync(warmArgs, "victory-warm", "Construindo PSOs observados", dx12Recovery);
            PreloadProgress.Value = 100;
            StatusText.Text = "Pré-carregamento concluído. O cache será reutilizado na próxima sessão.";
        }
        catch (Exception ex) { PreloadProgress.IsIndeterminate = false; StatusText.Text = "Pré-carregamento falhou: " + ex.Message; }
        finally { PreloadButton.IsEnabled = true; await Task.Delay(850); PreloadProgress.Visibility = Visibility.Collapsed; }
    }
    string PreloadKey()
    {
        var activeRuntime = UsesVodkaBackend ? VodkaRuntime : UsesNvidiaBackend ? NvidiaBackend : Runtime;
        if (!File.Exists(GameExe) || !File.Exists(activeRuntime)) return "";
        var gameInfo = new FileInfo(GameExe); var runtimeInfo = new FileInfo(activeRuntime);
        return string.Join("|", game, gameInfo.Length, gameInfo.LastWriteTimeUtc.Ticks, activeRuntime, runtimeInfo.Length, runtimeInfo.LastWriteTimeUtc.Ticks, Choice(GpuPicker), Choice(GraphicsPicker), NvidiaDriverFingerprint());
    }
    string NvidiaDriverFingerprint()
    {
        if (Choice(GpuPicker) != "NVIDIA" && !UsesNvidiaBackend) return "not-nvidia";
        try
        {
            using var probe = Process.Start(new ProcessStartInfo("nvidia-smi", "--query-gpu=driver_version,uuid --format=csv,noheader")
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
            });
            if (probe == null || !probe.WaitForExit(3000) || probe.ExitCode != 0) return "nvidia-unknown";
            return probe.StandardOutput.ReadToEnd().Trim().Replace("\r", "").Replace("\n", ";");
        }
        catch { return "nvidia-unknown"; }
    }
    bool PreloadIsCurrent()
    {
        try { return File.Exists(PreloadMarker) && File.ReadAllText(PreloadMarker) == PreloadKey(); }
        catch { return false; }
    }
    void SavePreloadMarker()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(PreloadMarker)!);
        File.WriteAllText(PreloadMarker, PreloadKey());
    }
    void LaunchClick(object sender, RoutedEventArgs e)
    {
        if (!Ready()) return;
        if (UsesVodkaBackend)
        {
            LaunchVodkaBackend();
            return;
        }
        if (UsesNvidiaBackend)
        {
            LaunchNvidiaBackend();
            return;
        }
        // This is an isolated rendering policy, not a cache or game-file transplant.
        // It matches the proven NVIDIA path while leaving frame generation disabled.
        var nvidiaCompatibility = Choice(GraphicsPicker) == "NVIDIA Compatibilidade";
        var dx12Recovery = Choice(GraphicsPicker) == "DX12 Recuperação (experimental)";
        var descriptorWindow = UsesDescriptorWindow;
        var texture = nvidiaCompatibility ? "86" : Choice(GraphicsPicker) == "Compatibilidade" ? "80" : Choice(GraphicsPicker) == "Texturas" ? "88" : "84";
        var stage = Choice(PerformancePicker) == "Preload" ? "8" : "16";
        var onePad = Choice(InputPicker) == "Separados" ? "0" : "1";
        var adapter = Choice(GpuPicker) switch { "AMD" => "amd", "NVIDIA" => "nvidia", _ => "auto" };
        var dlss = nvidiaCompatibility ? "performance" : "off";
        var preset = nvidiaCompatibility ? "m" : "k";
        // The NVIDIA compatibility path keeps title memory in its shared
        // allocation.  The experimental card-copy path can leave a buffer in
        // COPY_DEST immediately before a root SRV bind, which D3D12 correctly
        // rejects and NVIDIA then reports as a device hang.
        // Match the known-good NVIDIA presentation profile: it keeps two
        // card-side staging steps for indirect/texture work instead of the
        // zero-step diagnostic path that reaches only the loading UI.
        var cardSteps = nvidiaCompatibility ? "2" : "0";
        var indirectBatch = nvidiaCompatibility ? "2" : "0";
        var cardBufferFloor = "1024";
        var psoSerial = nvidiaCompatibility ? "1" : "0";
        var asyncSubmit = nvidiaCompatibility ? "1" : "0";
        // Do not discard the first world/lighting pass merely because its
        // pipeline takes longer than a UI frame.  The previous 24 ms / 100 ms
        // limits plus WAIT_ONCE turned a cold pipeline into a permanent
        // missing draw for that scene.  This is intentionally scoped to the
        // native NVIDIA compatibility profile; the local NVIDIA backend keeps
        // its own established settings.
        var pipelineWait = nvidiaCompatibility ? "500" : "24";
        var screenWait = nvidiaCompatibility ? "10000" : "100";
        var waitOnce = nvidiaCompatibility ? "0" : "1";
        // New descriptors are held behind a neutral resource until their
        // upload has completed.  NVIDIA is most sensitive to a list sampling
        // a slot changed while that list was already in flight.
        var showAfter = nvidiaCompatibility ? "1" : "0";
        var args = $"play \"{GameExe}\" --series-s --dlss {dlss} --fps 1000 --no-framegen-ready --set VICTORY_ADAPTER={adapter} --set VICTORY_TEXTURE_ROOM_PERCENT={texture} --set VICTORY_TEXTURE_STAGE_MS={stage} --set VICTORY_TEXTURE_CATCHUP=0 --set VICTORY_ONE_PAD={onePad} --set VICTORY_PIPELINE_BOOK=1 --set VICTORY_PIPELINE_WAIT_ONCE={waitOnce} --set VICTORY_BVH_BUILDER=1 --set VICTORY_WATER_LIGHT= --set VICTORY_AMBIENT=0.8 --set VICTORY_AMBIENT_AIR=1.5 --set VICTORY_AMBIENT_SPECULAR=1 --set VICTORY_EARLY_DEPTH=1 --set VICTORY_BUILT_MEMORY=1 --set VICTORY_GFX10_MEMORY_DESC={(dx12Recovery ? "1" : "0")} --set VICTORY_DESC_RECOVER={(dx12Recovery ? "1" : "0")} --set VICTORY_DESCRIPTOR_VIRTUALIZE={(descriptorWindow ? "1" : "0")} --set VICTORY_TEXTURE_FILL=1 --set VICTORY_VIEW_BYTES=1 --set VICTORY_WC_NO_BACK=0 --set VICTORY_FIXED_CACHE=1 --set VICTORY_COPY_WIDE=1 --set VICTORY_RELAY=0 --set VICTORY_ASYNC_SUBMIT={asyncSubmit} --set VICTORY_LAND_ASIDE={asyncSubmit} --set VICTORY_CARD_BUFFERS=0 --set VICTORY_CARD_STEPS={cardSteps} --set VICTORY_UPLOAD_AHEAD=0 --set VICTORY_SHOW_AFTER={showAfter} --set VICTORY_INDIRECT_BATCH={indirectBatch} --set VICTORY_CARD_BUFFERS_MIN_KB={cardBufferFloor} --set VICTORY_PSO_SERIAL={psoSerial} --set VICTORY_DLSS_PRESET={preset} --set VICTORY_MENU_CONSOLE=series-s --set VICTORY_MENU_RES=1080to1440 --set VICTORY_MENU_DLSS={dlss} --set VICTORY_MENU_FRAMEGEN=0 --set VICTORY_MENU_FPS=1000 --set VICTORY_FRAME_INTERVAL_MS=0 --set VICTORY_PIPELINE_WAIT_MS={pipelineWait} --set VICTORY_SCREEN_WAIT_MS={screenWait} --set VICTORY_LOG=info";
        // A ProcessStartInfo with a custom environment cannot be started with
        // UseShellExecute=true. NVIDIA Compatibilidade sets the PSO worker
        // limit, so the old combination made the click fail before the
        // runtime process existed. The runtime owns the game window; hiding
        // only its console does not hide that child window.
        var start = new ProcessStartInfo(Runtime, args) {
            WorkingDirectory = repo,
            UseShellExecute = false,
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden,
        };
        // Avoid a cold-cache PSO burst on NVIDIA. This keeps the driver from
        // receiving a large compilation wave while the title is loading.
        if (nvidiaCompatibility) start.Environment["VICTORY_PIPELINE_WORKERS"] = "1";
        try
        {
            if (Process.Start(start) == null) throw new InvalidOperationException("o runtime não iniciou");
            StatusText.Text = nvidiaCompatibility ? "Perfil NVIDIA Compatibilidade iniciado: PSOs seriais, descritores publicados após upload e DLSS Performance." : descriptorWindow ? "Perfil NVIDIA Janela de Descritores iniciado: remapeamento lógico→físico ativado dentro do limite do driver." : dx12Recovery ? "Perfil DX12 Recuperação iniciado: fallback GFX10 para descritores de memória e recuperação estreita de descritores ativos." : "Sessão nativa iniciada: DLSS e Frame Generation desligados para validar a cena; pipelines continuam em segundo plano.";
        }
        catch (Exception ex)
        {
            StatusText.Text = "Não foi possível iniciar o jogo: " + ex.Message;
        }
    }
    void LaunchVodkaBackend()
    {
        var d3d12 = Path.Combine(VodkaRoot, "D3D12", "D3D12Core.dll");
        if (!File.Exists(VodkaRuntime) || !File.Exists(d3d12))
        {
            StatusText.Text = "Runtime padrão incompleto. Reinstale o pacote do Scarlet Vanguard.";
            return;
        }
        try
        {
            Directory.CreateDirectory(VodkaCache);
            Directory.CreateDirectory(VodkaData);
            var start = new ProcessStartInfo(VodkaRuntime, $"run \"{GameExe}\" --execute --console series-s")
            {
                WorkingDirectory = VodkaRoot,
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden,
            };
            foreach (var key in start.Environment.Keys.Where(k => k.StartsWith("LARP_", StringComparison.OrdinalIgnoreCase) || k.StartsWith("VICTORY_", StringComparison.OrdinalIgnoreCase)).ToArray()) start.Environment.Remove(key);
            start.Environment["LARP_CACHE_DIR"] = VodkaCache;
            start.Environment["LARP_DATA_DIR"] = VodkaData;
            start.Environment["LARP_RESOLUTION"] = "1920x1080";
            start.Environment["LARP_FRAME_RATE"] = "60";
            if (Process.Start(start) == null) throw new InvalidOperationException("o runtime padrão não iniciou");
            StatusText.Text = "Padrão estável iniciado: cache e dados locais isolados do jogo.";
        }
        catch (Exception ex)
        {
            StatusText.Text = "Não foi possível iniciar o Padrão estável: " + ex.Message;
        }
    }
    void LaunchNvidiaBackend()
    {
        if (!File.Exists(NvidiaBackend))
        {
            StatusText.Text = "Backend NVIDIA local ausente: " + NvidiaBackend;
            return;
        }
        try
        {
            Directory.CreateDirectory(NvidiaBackendCache);
            Directory.CreateDirectory(NvidiaBackendData);
            Directory.CreateDirectory(Path.GetDirectoryName(NvidiaBackendMenu)!);
            var preloadProfile = Choice(PerformancePicker) == "Preload";
            EnsureNvidiaVisualProfile(preloadProfile);
            // Apply the NVIDIA-compatible execution plan. Every
            // VICTORY_* inherited from a terminal/session is removed first so
            // the known-good cache and presentation policy are deterministic.
            var args = $"run \"{GameExe}\" --execute --console series-s";
            var start = new ProcessStartInfo(NvidiaBackend, args)
            {
                WorkingDirectory = Path.GetDirectoryName(NvidiaBackend)!,
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden,
            };
            foreach (var key in start.Environment.Keys.Where(k => k.StartsWith("VICTORY_", StringComparison.OrdinalIgnoreCase)).ToArray()) start.Environment.Remove(key);
            var vars = new Dictionary<string, string>
            {
                ["VICTORY_THIN"] = "1", ["VICTORY_JOIN_PARTS"] = "8", ["VICTORY_RELAY"] = "2", ["VICTORY_RELAY_COPY"] = "1",
                ["VICTORY_WIDE_BACK"] = "1", ["VICTORY_CARD_REHASH_RUNS"] = "1", ["VICTORY_JOIN_COPIES"] = "1", ["VICTORY_CARD_STEPS"] = "2",
                // Read contiguous title-memory pages in bounded chunks. The
                // shadow comparison remains page-accurate, while the runtime
                // avoids one guarded read/syscall per page on streaming-heavy
                // frames.
                ["VICTORY_COPY_WIDE"] = "1",
                ["VICTORY_CARD_AWAKE"] = "1", ["VICTORY_CARD_BUFFERS_MIN_KB"] = "64", ["VICTORY_INDIRECT_WINDOW"] = "1", ["VICTORY_INDIRECT_BATCH"] = "2",
                ["VICTORY_UPLOAD_AHEAD"] = "1", ["VICTORY_SHOW_AFTER"] = "1", ["VICTORY_MAP_THREADS"] = "1", ["VICTORY_WC_NO_BACK"] = "1",
                ["VICTORY_WC_NO_BACK_MIN_KB"] = "1024", ["VICTORY_SOFT_VIEWS"] = "copies", ["VICTORY_TEXTURE_POOL"] = "1", ["VICTORY_RIPE_BLOCKS"] = "0",
                ["VICTORY_TEXTURE_NO_WAIT"] = "1", ["VICTORY_TEXTURE_CATCHUP"] = "0", ["VICTORY_TEXTURE_STAGE_MS"] = "16", ["VICTORY_LEVELS_ON_DEMAND"] = preloadProfile ? "1" : "0",
                ["VICTORY_PRELUDE_UPLOADS"] = "1", ["VICTORY_SHOW_NEW_LATER"] = "1", ["VICTORY_POOL_SMALL"] = "0", ["VICTORY_TABLED_REREAD"] = "1",
                ["VICTORY_QUEUE_HOST_TEXTURES"] = "0", ["VICTORY_HEAP_SYNC_FIRST"] = "1", ["VICTORY_SYNC_IN_PLACE"] = "1", ["VICTORY_SPANS_QUICK"] = "1",
                ["VICTORY_SYNC_FINE"] = "1", ["VICTORY_HEAP_SYNC_AT_SUBMIT"] = "1", ["VICTORY_AMBIENT"] = "0.8", ["VICTORY_AMBIENT_AIR"] = "1.5",
                ["VICTORY_AMBIENT_SPECULAR"] = "1", ["VICTORY_EARLY_DEPTH"] = "1", ["VICTORY_LEAVE_OUT"] = "02384a60fda6f2d0,731a39171b568298",
                // Foxhound's measured guard path: faults no longer serialize
                // all title writers, repeated stores stay beside the guard,
                // and workers that unblock a frame are scheduled promptly.
                ["VICTORY_FAULT_UNLOCKED"] = "1", ["VICTORY_STORE_BESIDE"] = "1", ["VICTORY_GUARD_HOT"] = "50", ["VICTORY_HELPER_PRIORITY"] = "1",
                // Frame generation is off in this profile. Keeping its
                // reserved surfaces nevertheless costs roughly 1.5--2 GiB on
                // NVIDIA and was forcing the streaming queue to evict foliage
                // and terrain textures. Give that budget back to real scene
                // textures instead of manufacturing presentation frames.
                ["VICTORY_PIPELINE_BOOK"] = "1", ["VICTORY_TEXTURE_ROOM_PERCENT"] = "92", ["VICTORY_UPLOAD_LOW"] = "0", ["VICTORY_LOG"] = "warn",
                // A cold gameplay scene can queue hundreds of PSOs. The
                // default 500 ms wait turns every still-building PSO into a
                // frame stall even though that draw is dropped afterwards.
                // Keep the compiler running, but give a frame a short shared
                // budget and let already-timed-out PSOs join a later frame.
                // Four workers leave CPU time for list translation, streaming
                // and the title instead of saturating all logical processors.
                ["VICTORY_PIPELINE_WAIT_MS"] = "24", ["VICTORY_PIPELINE_WAIT_ONCE"] = "1",
                ["VICTORY_PIPELINE_WAIT_SHARED"] = "1", ["VICTORY_PIPELINE_WORKERS"] = "4", ["VICTORY_PSO_SERIAL"] = "0",
                ["VICTORY_LAND_ASIDE"] = "1", ["VICTORY_PRELUDE_AHEAD"] = "1", ["VICTORY_LIST_CLOSED_POOL"] = "1",
                // The Series shader that lights water tiles assumes the
                // console wave layout. On NVIDIA it is explicitly documented
                // by the runtime as producing green/dark blocks. Keep the
                // compatible water surface and skip only that bad light pass.
                ["VICTORY_WATER_LIGHT"] = "", ["VICTORY_DLSS"] = "", ["VICTORY_FRAMEGEN"] = "0", ["VICTORY_FRAMEGEN_X"] = "0",
                ["VICTORY_MENU_FILE"] = NvidiaBackendMenu, ["VICTORY_MENU_PLAY"] = NvidiaBackend,
                ["VICTORY_MENU_ARGS"] = args, ["VICTORY_MENU_CONSOLE"] = "series-s", ["VICTORY_MENU_RES"] = "1080to1440",
                // The reference launcher represents "unlimited" as a 1 ms
                // clock interval.  Pass it explicitly because this direct
                // backend path does not go through `victory play`, which
                // would otherwise inject this setting for us.
                ["VICTORY_FRAME_INTERVAL_US"] = "1000", ["VICTORY_MENU_DLSS"] = "off", ["VICTORY_MENU_FRAMEGEN"] = "0", ["VICTORY_MENU_FPS"] = "1000",
                // RTX 30-series drivers may cap a shader-visible resource
                // heap below the title's logical descriptor count.  This asks
                // the translator to bind its logical-to-physical remap buffer
                // instead of replacing out-of-window views with null.
                ["VICTORY_DESCRIPTOR_VIRTUALIZE"] = UsesDescriptorWindow ? "1" : "0",
                ["VICTORY_GAME_DIR"] = game, ["VICTORY_CACHE_DIR"] = NvidiaBackendCache, ["VICTORY_DATA_DIR"] = NvidiaBackendData,
            };
            // Do not ask the runtime to load Streamline from a directory that
            // is not part of this local package. With DLSS off it is neither
            // needed nor a valid fallback for presentation.
            if (Directory.Exists(NvidiaBackendDlls)) vars["VICTORY_STREAMLINE_DIR"] = NvidiaBackendDlls;
            foreach (var pair in vars) start.Environment[pair.Key] = pair.Value;
            if (Process.Start(start) == null) throw new InvalidOperationException("o backend NVIDIA não iniciou");
            StatusText.Text = preloadProfile
                ? "Backend NVIDIA iniciado: preload e níveis de textura sob demanda solicitados; o runtime confirma suporte DX12 automaticamente."
                : "Backend NVIDIA local iniciado diretamente: cache e dados próprios; nenhum arquivo do jogo foi alterado.";
        }
        catch (Exception ex) { StatusText.Text = "Não foi possível iniciar o backend NVIDIA: " + ex.Message; }
    }
    void EnsureNvidiaVisualProfile(bool preloadProfile = false)
    {
        // Keep transport, residency and unsupported-feature policy owned by
        // Scarlet. Visual controls belong to the user-facing F1 page below.
        // A discrete NVIDIA GPU cannot expose the Xbox unified-memory fabric;
        // the protected entries are the D3D12 copy/residency policy that
        // avoids pretending otherwise.
        var protectedValues = new Dictionary<string, string>
        {
            ["VICTORY_TEXTURE_ROOM_PERCENT"] = "92",
            // PC dGPUs do not have the Xbox unified-memory fabric. Keep the
            // title's canonical bytes in system memory, but put small shader
            // buffers on the card and overlap texture uploads with rendering.
            // These are real D3D12 residency/copy policies, not a fake shared
            // heap that would add PCIe traffic and burden the CPU.
            ["VICTORY_CARD_BUFFERS_MIN_KB"] = "64",
            ["VICTORY_UPLOAD_AHEAD"] = "1",
            ["VICTORY_SHOW_AFTER"] = "1",
            ["VICTORY_QUEUE_HOST_TEXTURES"] = "0",
            ["VICTORY_POOL_SMALL"] = "0",
            ["VICTORY_COPY_WIDE"] = "1",
            // This package deliberately ships without Streamline/DLSS DLLs.
            // An old F1 selection of performance could override the launch
            // environment after startup and leave the final output unbound.
            ["VICTORY_MENU_DLSS"] = "off",
            ["VICTORY_DLSS_PRESET"] = "",
            ["VICTORY_MENU_FRAMEGEN"] = "0",
            ["VICTORY_FRAMEGEN"] = "0",
            ["VICTORY_FRAMEGEN_X"] = "0",
            ["VICTORY_REUPLOAD_WHEN_FULL"] = "1",
            ["VICTORY_FAULT_UNLOCKED"] = "1",
            ["VICTORY_STORE_BESIDE"] = "1",
            ["VICTORY_GUARD_HOT"] = "50",
            ["VICTORY_HELPER_PRIORITY"] = "1",
            ["VICTORY_DESCRIPTOR_VIRTUALIZE"] = UsesDescriptorWindow ? "1" : "0",
            ["VICTORY_PIPELINE_WAIT_MS"] = "24",
            ["VICTORY_PIPELINE_WAIT_ONCE"] = "1",
            ["VICTORY_PIPELINE_WAIT_SHARED"] = "1",
            ["VICTORY_PIPELINE_WORKERS"] = "4",
            ["VICTORY_PSO_SERIAL"] = "0",
            // On supported DX12 adapters this avoids reserving VRAM for mip
            // levels the title has not placed. It is opt-in through Preload:
            // the stable profile retains conventional full resources.
            ["VICTORY_LEVELS_ON_DEMAND"] = preloadProfile ? "1" : "0",
        };
        var visualDefaults = new Dictionary<string, string>
        {
            ["VICTORY_WATER_LIGHT"] = "",
            ["VICTORY_AMBIENT"] = "0.8",
            ["VICTORY_AMBIENT_AIR"] = "1.5",
            ["VICTORY_AMBIENT_SPECULAR"] = "1",
            ["VICTORY_EARLY_DEPTH"] = "1",
            ["VICTORY_SOFT_VIEWS"] = "copies",
            ["VICTORY_TEXTURE_NO_WAIT"] = "1",
            ["VICTORY_MENU_FPS"] = "1000",
            ["VICTORY_MENU_RES"] = "1080to1440",
            ["VICTORY_FPS_LINE"] = "1",
            ["VICTORY_PANEL"] = "0",
        };
        var lines = File.Exists(NvidiaBackendMenu) ? File.ReadAllLines(NvidiaBackendMenu).ToList() : new List<string>();
        foreach (var pair in protectedValues)
        {
            var prefix = pair.Key + "=";
            var at = lines.FindIndex(line => line.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
            var line = prefix + pair.Value;
            if (at >= 0) lines[at] = line; else lines.Add(line);
        }
        foreach (var pair in visualDefaults)
        {
            var prefix = pair.Key + "=";
            if (lines.Any(line => line.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))) continue;
            lines.Add(prefix + pair.Value);
        }
        File.WriteAllLines(NvidiaBackendMenu, lines);
    }
    void OpenLogClick(object sender, RoutedEventArgs e) { Directory.CreateDirectory(LogDir); Process.Start(new ProcessStartInfo("explorer.exe", "\"" + LogDir + "\"") { UseShellExecute = true }); }
    bool Ready()
    {
        if (!File.Exists(GameExe)) { StatusText.Text = "Selecione uma instalação válida com game_scarlett_master.exe."; return false; }
        if (UsesVodkaBackend)
        {
            if (File.Exists(VodkaRuntime) && File.Exists(Path.Combine(VodkaRoot, "D3D12", "D3D12Core.dll"))) return true;
            StatusText.Text = "Runtime padrão incompleto. Reinstale o pacote do Scarlet Vanguard.";
            return false;
        }
        if (UsesNvidiaBackend)
        {
            if (File.Exists(NvidiaBackend)) return true;
            StatusText.Text = "Backend NVIDIA local ausente: " + NvidiaBackend;
            return false;
        }
        if (File.Exists(Runtime)) return true;
        StatusText.Text = "Runtime VanguardXPort ausente."; return false;
    }
    void Run(string args, string name)
    {
        Directory.CreateDirectory(LogDir); var log = Path.Combine(LogDir, name + "-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".log");
        using var p = Process.Start(new ProcessStartInfo(Runtime, args) { WorkingDirectory = repo, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true });
        var stdout = p!.StandardOutput.ReadToEndAsync(); var stderr = p.StandardError.ReadToEndAsync();
        p.WaitForExit(); Task.WaitAll(stdout, stderr);
        File.WriteAllText(log, stdout.Result + stderr.Result); if (p.ExitCode != 0) throw new InvalidOperationException("veja " + Path.GetFileName(log));
    }
    async Task RunWithProgressAsync(string args, string name, string phase, bool dx12Recovery = false)
    {
        Directory.CreateDirectory(LogDir);
        var log = Path.Combine(LogDir, name + "-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".log");
        var transcript = new StringBuilder();
        using var p = new Process();
        p.StartInfo = new ProcessStartInfo(Runtime, args) { WorkingDirectory = repo, UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden, RedirectStandardOutput = true, RedirectStandardError = true };
        if (dx12Recovery)
        {
            p.StartInfo.Environment["VICTORY_GFX10_MEMORY_DESC"] = "1";
            p.StartInfo.Environment["VICTORY_DESC_RECOVER"] = "1";
            p.StartInfo.Environment["VICTORY_BUILT_MEMORY"] = "1";
        }
        DataReceivedEventHandler receive = (_, e) =>
        {
            if (string.IsNullOrWhiteSpace(e.Data)) return;
            lock (transcript) transcript.AppendLine(e.Data);
            Dispatcher.BeginInvoke(() => ReportPreloadLine(phase, e.Data));
        };
        p.OutputDataReceived += receive; p.ErrorDataReceived += receive;
        if (!p.Start()) throw new InvalidOperationException("não foi possível iniciar o runtime");
        p.BeginOutputReadLine(); p.BeginErrorReadLine();
        await p.WaitForExitAsync();
        lock (transcript) File.WriteAllText(log, transcript.ToString());
        if (p.ExitCode != 0) throw new InvalidOperationException("veja " + Path.GetFileName(log));
    }
    async Task RunNvidiaWithProgressAsync(string args, string name, string phase)
    {
        Directory.CreateDirectory(LogDir);
        Directory.CreateDirectory(NvidiaBackendCache);
        Directory.CreateDirectory(NvidiaBackendData);
        var log = Path.Combine(LogDir, name + "-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".log");
        var transcript = new StringBuilder();
        using var p = new Process();
        p.StartInfo = new ProcessStartInfo(NvidiaBackend, args)
        {
            WorkingDirectory = Path.GetDirectoryName(NvidiaBackend)!,
            UseShellExecute = false,
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        // Use the very same cache namespace as LaunchNvidiaBackend.  The
        // preloader deliberately does not touch the native Vanguard cache or
        // the game installation.
        foreach (var key in p.StartInfo.Environment.Keys.Where(k => k.StartsWith("VICTORY_", StringComparison.OrdinalIgnoreCase)).ToArray()) p.StartInfo.Environment.Remove(key);
        var vars = new Dictionary<string, string>
        {
            ["VICTORY_GAME_DIR"] = game, ["VICTORY_CACHE_DIR"] = NvidiaBackendCache, ["VICTORY_DATA_DIR"] = NvidiaBackendData,
            ["VICTORY_MENU_FILE"] = NvidiaBackendMenu,
            ["VICTORY_MENU_PLAY"] = NvidiaBackend, ["VICTORY_MENU_CONSOLE"] = "series-s",
            ["VICTORY_PIPELINE_BOOK"] = "1", ["VICTORY_SOFT_VIEWS"] = "copies", ["VICTORY_WC_NO_BACK"] = "1",
            // A warm-up must compile the same shader/pipeline variants the
            // NVIDIA runtime will bind.  Otherwise it warms a different
            // cache key and gameplay still compiles PSOs on its first frame.
            ["VICTORY_DESCRIPTOR_VIRTUALIZE"] = UsesDescriptorWindow ? "1" : "0",
            ["VICTORY_PIPELINE_WORKERS"] = "4", ["VICTORY_PSO_SERIAL"] = "0",
            ["VICTORY_MENU_RES"] = "1080to1440", ["VICTORY_MENU_DLSS"] = "off",
            ["VICTORY_VIEW_BYTES"] = "1", ["VICTORY_FRAME_INTERVAL_US"] = "1000", ["VICTORY_LOG"] = "warn",
        };
        if (Directory.Exists(NvidiaBackendDlls)) vars["VICTORY_STREAMLINE_DIR"] = NvidiaBackendDlls;
        foreach (var pair in vars) p.StartInfo.Environment[pair.Key] = pair.Value;
        DataReceivedEventHandler receive = (_, e) =>
        {
            if (string.IsNullOrWhiteSpace(e.Data)) return;
            lock (transcript) transcript.AppendLine(e.Data);
            Dispatcher.BeginInvoke(() => ReportPreloadLine(phase, e.Data));
        };
        p.OutputDataReceived += receive; p.ErrorDataReceived += receive;
        if (!p.Start()) throw new InvalidOperationException("não foi possível iniciar o backend NVIDIA");
        p.BeginOutputReadLine(); p.BeginErrorReadLine();
        await p.WaitForExitAsync();
        lock (transcript) File.WriteAllText(log, transcript.ToString());
        if (p.ExitCode != 0) throw new InvalidOperationException("veja " + Path.GetFileName(log));
    }
    void ReportPreloadLine(string phase, string line)
    {
        var match = Regex.Match(line, @"(?<!\d)(\d+)\s*/\s*(\d+)(?!\d)");
        if (match.Success && double.TryParse(match.Groups[1].Value, out var current) && double.TryParse(match.Groups[2].Value, out var total) && total > 0)
        {
            PreloadProgress.IsIndeterminate = false; PreloadProgress.Value = Math.Clamp(current * 100d / total, 0, 99);
            StatusText.Text = phase + ": " + current + " / " + total;
        }
        else if (line.Contains("shader", StringComparison.OrdinalIgnoreCase) || line.Contains("pipeline", StringComparison.OrdinalIgnoreCase) || line.Contains("cache", StringComparison.OrdinalIgnoreCase))
            StatusText.Text = phase + ": " + line.Trim();
    }
}
