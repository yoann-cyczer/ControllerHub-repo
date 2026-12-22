using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using ControllerHub.Models;
using ControllerHub.Services;

namespace ControllerHub;

public partial class MainWindow : Window
{
    private readonly ControllerService _service = new();
    private readonly DispatcherTimer _scanTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly DispatcherTimer _readTimer = new() { Interval = TimeSpan.FromMilliseconds(33) };

    private readonly List<MappingProfile> _profiles = LoadProfiles();
    private readonly PlayerManager _players;

    // Lecture HID réservée au testeur, quand la manette sélectionnée n'est pas un joueur.
    private readonly DualSenseSession _testerSession = new();

    private ControllerEntry? _selected;
    private bool _suppressSelection;
    private List<string> _knownIds = new();

    public MainWindow()
    {
        InitializeComponent();

        _players = new PlayerManager(_profiles);

        _scanTimer.Tick += (_, _) =>
        {
            Rescan();
            // Sans manette sélectionnée, le testeur affiche le diagnostic HID.
            if (_selected is null)
            {
                TesterText.Text = HidDiagnostics.Describe(Windows.Gaming.Input.RawGameController.RawGameControllers.Count);
            }
        };
        _readTimer.Tick += (_, _) =>
        {
            _players.Tick();
            UpdateTester();
        };

        Loaded += (_, _) =>
        {
            Rescan();
            _scanTimer.Start();
            _readTimer.Start();
        };
        Closed += (_, _) =>
        {
            _scanTimer.Stop();
            _readTimer.Stop();
            _players.Dispose();
            _testerSession.Dispose();
        };
    }

    private static List<MappingProfile> LoadProfiles()
    {
        var profiles = MappingStore.Load(out var error);
        if (error is not null)
        {
            System.Diagnostics.Debug.WriteLine(error);
        }
        return profiles;
    }

    /// <summary>Recherche les manettes et ne reconstruit la liste que si elle a changé.</summary>
    private void Rescan()
    {
        var entries = _service.Scan(_players.VirtualXInputIndexes());
        var ids = entries.Select(e => e.Id).ToList();

        if (ids.SequenceEqual(_knownIds))
        {
            return;
        }

        _knownIds = ids;
        var previousId = _selected?.Id;

        // Libère les joueurs dont la manette a été débranchée.
        if (_players.Sync(entries))
        {
            RefreshPlayers();
        }

        _suppressSelection = true;
        ControllerList.ItemsSource = entries.Where(e => e.Family != ControllerFamily.Xbox).ToList();
        XboxList.ItemsSource = entries.Where(e => e.Family == ControllerFamily.Xbox).ToList();
        _suppressSelection = false;

        // Conserve la sélection si la manette est toujours là.
        var match = entries.FirstOrDefault(e => e.Id == previousId) ?? entries.FirstOrDefault();
        SetSelection(match);

        StatusText.Text = entries.Count switch
        {
            0 => "Aucune manette détectée",
            1 => "1 manette détectée",
            _ => $"{entries.Count} manettes détectées"
        };

        var xboxCount = entries.Count(e => e.Family == ControllerFamily.Xbox);
        ControllerCountText.Text = (entries.Count - xboxCount).ToString();
        XboxCountText.Text = xboxCount.ToString();
        GlobalBadgeText.Text = entries.Count switch
        {
            0 => "Aucune manette",
            1 => "1 manette détectée",
            _ => $"{entries.Count} manettes détectées"
        };
    }

    private void ControllerList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressSelection)
        {
            return;
        }

        var entry = ControllerList.SelectedItem as ControllerEntry;
        if (entry is null && XboxList.SelectedItem is not null)
        {
            return;
        }

        ClearOtherList(XboxList);
        ShowSelected(entry);
    }

    private void XboxList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressSelection)
        {
            return;
        }

        var entry = XboxList.SelectedItem as ControllerEntry;
        if (entry is null && ControllerList.SelectedItem is not null)
        {
            return;
        }

        ClearOtherList(ControllerList);
        ShowSelected(entry);
    }

    /// <summary>Sélectionne la manette dans la liste qui lui correspond, et vide l'autre liste.</summary>
    private void SetSelection(ControllerEntry? match)
    {
        _suppressSelection = true;
        ControllerList.SelectedItem = match is not null && match.Family != ControllerFamily.Xbox ? match : null;
        XboxList.SelectedItem = match is not null && match.Family == ControllerFamily.Xbox ? match : null;
        _suppressSelection = false;
        ShowSelected(match);
    }

    private void ClearOtherList(ListBox other)
    {
        _suppressSelection = true;
        other.SelectedItem = null;
        _suppressSelection = false;
    }

    private void ShowSelected(ControllerEntry? entry)
    {
        _selected = entry;

        if (_selected is null)
        {
            TitleText.Text = "Aucune manette sélectionnée";
            DetailText.Text = "Branchez une manette en USB ou en Bluetooth.";
            PairingText.Text = string.Empty;
            TesterText.Text = string.Empty;
            return;
        }

        TitleText.Text = ControllerDb.FamilyName(_selected.Family);
        var vidPid = _selected.Vid == 0 && _selected.Pid == 0
            ? "—"
            : $"{_selected.Vid:X4}:{_selected.Pid:X4}";
        DetailText.Text = $"{_selected.Name}\nConnexion : {_selected.Connection}    VID:PID {vidPid}";
        PairingText.Text = ControllerDb.PairingHint(_selected.Family);
    }

    /// <summary>Affiche la lecture de la manette sélectionnée. Les états envoyés aux joueurs sont gérés par PlayerManager.</summary>
    private static readonly Brush IdleBrush = new SolidColorBrush(Color.FromRgb(0x26, 0x2C, 0x3D));
    private static readonly Brush PressedBrush = new SolidColorBrush(Color.FromRgb(0x4F, 0xA3, 0xFF));

    /// <summary>État normalisé de la manette sélectionnée, ou null si indisponible.</summary>
    private PadState? GetPadState(ControllerEntry entry)
    {
        if (entry.DInputGuid is { } guid)
        {
            return DirectInputPads.Read(guid, out _);
        }

        if (entry.Gamepad is not null)
        {
            return PadMapper.Read(entry, _profiles, out _);
        }

        return null;
    }

    /// <summary>Colore les boutons du visuel selon l'état de la manette.</summary>
    private void DrawPad(PadState s)
    {
        static void Lit(Shape shape, bool on) => shape.Fill = on ? PressedBrush : IdleBrush;

        Lit(BtnY, s.Y); Lit(BtnA, s.A); Lit(BtnX, s.X); Lit(BtnB, s.B);
        Lit(BtnLB, s.LeftShoulder); Lit(BtnRB, s.RightShoulder);
        Lit(BtnBack, s.Back); Lit(BtnStart, s.Start); Lit(BtnGuide, s.Guide);
        Lit(DUp, s.DpadUp); Lit(DDown, s.DpadDown); Lit(DLeft, s.DpadLeft); Lit(DRight, s.DpadRight);
        Lit(LStickBase, s.LeftThumb); Lit(RStickBase, s.RightThumb);

        // Gâchettes : opacité proportionnelle à la pression (0 à 1).
        BtnLT.Opacity = 0.2 + 0.8 * Math.Clamp(s.LeftTrigger, 0, 1);
        BtnRT.Opacity = 0.2 + 0.8 * Math.Clamp(s.RightTrigger, 0, 1);

        // Sticks : la pastille du stick se déplace dans un rayon de 8 px autour du centre.
        MoveDot(LStickBase, 164, 148, s.LeftX, s.LeftY);
        MoveDot(RStickBase, 276, 148, s.RightX, s.RightY);

        // Barres : axes de -1 à 1, gâchettes de 0 à 1.
        LxBar.Value = s.LeftX;
        RxBar.Value = s.RightX;
        L2Bar.Value = Math.Clamp(s.LeftTrigger, 0, 1);
        R2Bar.Value = Math.Clamp(s.RightTrigger, 0, 1);
    }

    private static void MoveDot(Ellipse dot, double cx, double cy, double x, double y)
    {
        const double radius = 8;
        Canvas.SetLeft(dot, cx + x * radius - dot.Width / 2);
        Canvas.SetTop(dot, cy - y * radius - dot.Height / 2);
    }

    private static string FormatState(PadState s)
    {
        var names = new List<string>();
        void Add(bool on, string name) { if (on) names.Add(name); }
        Add(s.A, "Croix"); Add(s.B, "Rond"); Add(s.X, "Carré"); Add(s.Y, "Triangle");
        Add(s.LeftShoulder, "L1"); Add(s.RightShoulder, "R1");
        Add(s.Back, "Créer"); Add(s.Start, "Options"); Add(s.Guide, "PS");
        Add(s.LeftThumb, "L3"); Add(s.RightThumb, "R3");
        Add(s.DpadUp, "Haut"); Add(s.DpadDown, "Bas"); Add(s.DpadLeft, "Gauche"); Add(s.DpadRight, "Droite");

        string buttons = names.Count == 0 ? "(aucun)" : string.Join(" + ", names);
        return $"Boutons : {buttons}\n" +
               $"Sticks : G {s.LeftX,5:+0.00;-0.00;0.00} {s.LeftY,5:+0.00;-0.00;0.00}   D {s.RightX,5:+0.00;-0.00;0.00} {s.RightY,5:+0.00;-0.00;0.00}\n" +
               $"Gâchettes : L2 {s.LeftTrigger:0.00}   R2 {s.RightTrigger:0.00}";
    }

    private void UpdateTester()
    {
        if (_selected is null)
        {
            return;
        }

        var slot = _players.FindSlot(_selected.Id);
        string? reason;

        if (slot is not null)
        {
            reason = slot.Reason;
        }
        else
        {
            PlayerManager.ReadState(_selected, _testerSession, _profiles, out reason);
        }

        var session = slot?.Session ?? _testerSession;
        bool isHidDirect = DualSenseSession.Supports(_selected.Family);
        var pad = GetPadState(_selected);
        if (pad is not null)
        {
            DrawPad(pad);
            TesterText.Text = FormatState(pad);
        }
        else
        {
            TesterText.Text = isHidDirect && session.Current is { } reader
                ? reader.Describe()
                : _service.ReadSnapshot(_selected);
        }

        // Diagnostic : identifiant de la manette réellement sélectionnée, en première ligne du testeur.
        TesterText.Text = $"Sélection : {_selected.Id} ({_selected.Connection})\n" + TesterText.Text;

        if (reason is not null)
        {
            StatusText.Text = reason;
        }
    }

    /// <summary>Carte affichée dans la liste des joueurs.</summary>
    private sealed record PlayerCard(PlayerSlot Slot, Brush Accent)
    {
        public string Title => Slot.Label;
        public string Subtitle => $"Joueur P{Slot.Number}";
    }

    /// <summary>Couleur propre à chaque joueur : P1 bleu, P2 vert, P3 orange, P4 rose.</summary>
    private static Brush AccentFor(int number) => number switch
    {
        1 => new SolidColorBrush(Color.FromRgb(0x3B, 0x82, 0xF6)),
        2 => new SolidColorBrush(Color.FromRgb(0x10, 0xB9, 0x81)),
        3 => new SolidColorBrush(Color.FromRgb(0xF5, 0x9E, 0x0B)),
        _ => new SolidColorBrush(Color.FromRgb(0xEC, 0x48, 0x99)),
    };

    /// <summary>Recharge la liste des joueurs affichée.</summary>
    private void RefreshPlayers()
    {
        PlayerList.ItemsSource = null;
        PlayerList.ItemsSource = _players.Slots
            .Where(s => s.IsOccupied)
            .Select(s => new PlayerCard(s, AccentFor(s.Number)))
            .ToList();
        PlayersCountText.Text = $"{_players.Slots.Count(s => s.IsOccupied)} / 4";
    }

    /// <summary>Ajoute la manette sélectionnée au premier joueur libre.</summary>
    private void AddPlayer_Click(object sender, RoutedEventArgs e)
    {
        if (_selected is null)
        {
            StatusText.Text = "Sélectionnez une manette";
            return;
        }

        var slot = _players.Assign(_selected, out var error);
        if (slot is null)
        {
            StatusText.Text = error;
            return;
        }

        // La manette est désormais lue par son joueur : on libère la lecture du testeur.
        _testerSession.Close();
        RefreshPlayers();
        StatusText.Text = error ?? $"{_selected.Title} ajouté comme P{slot.Number}";
    }

    /// <summary>Retire le joueur sélectionné dans la liste des joueurs.</summary>
    private void RemovePlayer_Click(object sender, RoutedEventArgs e)
    {
        if (PlayerList.SelectedItem is not PlayerCard card)
        {
            StatusText.Text = "Sélectionnez un joueur à retirer";
            return;
        }

        _players.Unassign(card.Slot);
        RefreshPlayers();
        StatusText.Text = $"P{card.Slot.Number} retiré";
    }

    /// <summary>Active ou supprime la conversion Xbox 360 pour tous les joueurs, avec un seul bouton.</summary>
    private void VirtualPadButton_Click(object sender, RoutedEventArgs e)
    {
        if (_players.ConversionEnabled)
        {
            _players.SetConversion(false);
            VirtualPadButton.Content = "Activer la conversion Xbox 360";
            StatusText.Text = "Conversion Xbox 360 supprimée";
            RefreshPlayers();
            return;
        }

        var error = _players.SetConversion(true);
        VirtualPadButton.Content = "Supprimer la conversion Xbox 360";
        StatusText.Text = error is null
            ? "Conversion Xbox 360 active"
            : $"Échec (ViGEmBus installé ?) : {error}";
        RefreshPlayers();
    }

    private async void Vibrate_Click(object sender, RoutedEventArgs e)
    {
        if (_selected is null)
        {
            StatusText.Text = "Sélectionnez une manette";
            return;
        }

        if (_selected.Gamepad is null && _selected.DInputGuid is null)
        {
            StatusText.Text = "Vibration disponible pour les manettes XInput et les DualSense";
            return;
        }

        VibrateButton.IsEnabled = false;
        var error = await _service.VibrateAsync(_selected);
        StatusText.Text = error ?? "Vibration envoyée";
        VibrateButton.IsEnabled = true;
    }

    private void OpenBluetooth_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo("ms-settings:bluetooth") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            StatusText.Text = $"Impossible d'ouvrir les paramètres : {ex.Message}";
        }
    }
}
