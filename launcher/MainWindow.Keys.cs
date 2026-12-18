using System.IO;
using System.Text.RegularExpressions;
using System.Windows.Input;

namespace Launcher;

// Keyboard bindings screen (CLAVIER > TOUCHES): the player picks an action, presses a key, and the launcher passes
// --keybind_<action>=<key> to the game. Only the bindings that differ from what the game has (its defaults, or the
// player's wwe2k17.toml) are passed, so the F4 menu in the game keeps working for everything else.
public partial class MainWindow
{
    // cvar suffix, French label, default value of the SDK (mnk_input_driver.cpp)
    static readonly (string Id, string Label, string Default)[] KeyActions =
    {
        ("lstick_up", "STICK GAUCHE HAUT", "W"), ("lstick_down", "STICK GAUCHE BAS", "S"),
        ("lstick_left", "STICK GAUCHE GAUCHE", "A"), ("lstick_right", "STICK GAUCHE DROITE", "D"),
        ("rstick_up", "STICK DROIT HAUT", "Up"), ("rstick_down", "STICK DROIT BAS", "Down"),
        ("rstick_left", "STICK DROIT GAUCHE", "Left"), ("rstick_right", "STICK DROIT DROITE", "Right"),
        ("a", "BOUTON A", "Semicolon,Space"), ("b", "BOUTON B", "Quote,Backspace"),
        ("x", "BOUTON X", "L"), ("y", "BOUTON Y", "P"),
        ("left_shoulder", "BOUTON LB", "1"), ("right_shoulder", "BOUTON RB", "3"),
        ("left_trigger", "GÂCHETTE LT", "Q,I"), ("right_trigger", "GÂCHETTE RT", "E,O"),
        ("lstick_press", "CLIC STICK GAUCHE", "F"), ("rstick_press", "CLIC STICK DROIT", "K"),
        ("dpad_up", "CROIX HAUT", "Shift+Up"), ("dpad_down", "CROIX BAS", "Shift+Down"),
        ("dpad_left", "CROIX GAUCHE", "Shift+Left"), ("dpad_right", "CROIX DROITE", "Shift+Right"),
        ("start", "START", "X,Return"), ("back", "BACK", "Z,Tab"),
    };

    string? capturingKey;   // the action waiting for a key press, null otherwise

    // What the game would use without the launcher: the player's wwe2k17.toml (saved from F4), else the default.
    string GameBinding(string id, string def)
    {
        try
        {
            var toml = Path.Combine(root, "wwe2k17.toml");
            if (File.Exists(toml))
            {
                var m = Regex.Match(File.ReadAllText(toml), "^keybind_" + Regex.Escape(id) + "\\s*=\\s*\"([^\"]*)\"", RegexOptions.Multiline);
                if (m.Success) return m.Groups[1].Value;
            }
        }
        catch { }
        return def;
    }

    string Binding(string id, string def) => cfg.Keys.TryGetValue(id, out var v) ? v : GameBinding(id, def);

    // The actions are shown one group at a time (left / right changes the group) so the list always fits the window.
    static readonly (string Name, string[] Ids)[] KeyGroups =
    {
        ("DÉPLACEMENT", new[] { "lstick_up", "lstick_down", "lstick_left", "lstick_right", "lstick_press" }),
        ("STICK DROIT", new[] { "rstick_up", "rstick_down", "rstick_left", "rstick_right", "rstick_press" }),
        ("BOUTONS", new[] { "a", "b", "x", "y" }),
        ("ÉPAULES ET GÂCHETTES", new[] { "left_shoulder", "right_shoulder", "left_trigger", "right_trigger" }),
        ("CROIX ET MENUS", new[] { "dpad_up", "dpad_down", "dpad_left", "dpad_right", "start", "back" }),
    };
    int keyGroup;

    static string Pretty(string key) => string.Join(" / ", key.Split(',').Select(k => k switch
    {
        "Semicolon" => ";", "Quote" => "'", "Comma" => ",", "Period" => ".", "Slash" => "/", "Backslash" => "\\",
        "LBracket" => "[", "RBracket" => "]", "Minus" => "-", "Plus" => "+", "Backtick" => "`", _ => k,
    }));

    void BuildKeys()
    {
        var group = KeyGroups[keyGroup];
        Add("GROUPE", "Gauche / droite pour changer de groupe de touches.", () => { },
            () => (keyGroup + 1) + "/" + KeyGroups.Length + "  ·  " + Tr(KeyGroups[keyGroup].Name),
            d => { keyGroup = (keyGroup + d + KeyGroups.Length) % KeyGroups.Length; capturingKey = null; Rebuild(); });
        foreach (var id in group.Ids)
        {
            var (id1, label, def1) = KeyActions.First(k => k.Id == id);
            Add(label, "Entrée : puis appuie sur la touche voulue (Échap pour annuler). Une seule touche par action.", () =>
            {
                capturingKey = id1;
                RefreshKeyValues();
                StatusText.Text = Tr("Appuie sur une touche pour « {0} » (Échap : annuler).", Tr(label));
            }, () => capturingKey == id1 ? Tr("APPUIE SUR UNE TOUCHE…") : Pretty(Binding(id1, def1)));
        }
        Add("TOUT RÉINITIALISER", "Remet toutes les touches par défaut du jeu (efface aussi celles choisies ici).", () =>
        {
            cfg.Keys.Clear();
            SaveSettings();
            RefreshKeyValues();
            StatusText.Text = Tr("Touches remises par défaut. Si tu as aussi changé des touches avec F4 dans le jeu, supprime les lignes keybind_ de wwe2k17.toml.");
        });
        Back();
    }

    void RefreshKeyValues()
    {
        Select(sel);   // redraws every row, values included
    }

    // Returns true when the key press was used to rebind.
    bool HandleKeyCapture(KeyEventArgs e)
    {
        if (capturingKey == null) return false;
        if (e.IsRepeat) { e.Handled = true; return true; }
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        e.Handled = true;
        if (key == Key.Escape) { capturingKey = null; RefreshKeyValues(); StatusText.Text = ""; return true; }
        var name = SdkKeyName(key);
        if (name == null) { StatusText.Text = Tr("Cette touche n'est pas utilisable."); return true; }
        var id = capturingKey; capturingKey = null;
        var def = KeyActions.First(k => k.Id == id).Default;
        if (name == GameBinding(id, def)) cfg.Keys.Remove(id); else cfg.Keys[id] = name;
        SaveSettings();
        RefreshKeyValues();
        StatusText.Text = Tr("Touche enregistrée : {0}.", name);
        return true;
    }

    // WPF key -> the names the game's keybind parser knows (sdk ui/keybinds.cpp).
    static string? SdkKeyName(Key k)
    {
        if (k >= Key.A && k <= Key.Z) return k.ToString();
        if (k >= Key.D0 && k <= Key.D9) return ((int)(k - Key.D0)).ToString();
        if (k >= Key.NumPad0 && k <= Key.NumPad9) return "Numpad" + (int)(k - Key.NumPad0);
        if (k >= Key.F1 && k <= Key.F12 && k != Key.F4) return k.ToString();   // F4 opens the game's menu
        return k switch
        {
            Key.OemTilde => "Backtick", Key.OemMinus => "Minus", Key.OemPlus => "Plus", Key.OemComma => "Comma",
            Key.OemPeriod => "Period", Key.OemSemicolon => "Semicolon", Key.OemQuestion => "Slash",
            Key.OemBackslash or Key.OemPipe => "Backslash", Key.OemOpenBrackets => "LBracket",
            Key.OemCloseBrackets => "RBracket", Key.OemQuotes => "Quote",
            Key.Return => "Return", Key.Space => "Space", Key.Tab => "Tab", Key.Back => "Backspace",
            Key.Delete => "Delete", Key.Insert => "Insert", Key.Home => "Home", Key.End => "End",
            Key.PageUp => "PageUp", Key.PageDown => "PageDown",
            Key.Left => "Left", Key.Right => "Right", Key.Up => "Up", Key.Down => "Down",
            Key.LeftShift or Key.RightShift => "Shift", Key.LeftCtrl or Key.RightCtrl => "Control",
            Key.LeftAlt or Key.RightAlt => "Alt",
            Key.Add => "NumpadPlus", Key.Subtract => "NumpadMinus", Key.Multiply => "NumpadStar", Key.Divide => "NumpadSlash",
            _ => null,
        };
    }

    void AddKeyArgs(Action<string> a)
    {
        foreach (var (id, _, _) in KeyActions)
            if (cfg.Keys.TryGetValue(id, out var v)) a("--keybind_" + id + "=" + v);
    }
}
