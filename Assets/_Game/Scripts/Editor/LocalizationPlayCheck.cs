using System;
using System.Collections;
using System.Linq;
using S;
using S.Battle;
using S.Battle.UI;
using S.Core;
using S.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

// Run in a separate batch editor, without -quit. Restore preferences even when a check fails.
public static class LocalizationPlayCheck
{
    const string Pending = "LocalizationPlayCheck.Pending";
    const string Preferences = "Menu.Options.v1";
    static IEnumerator steps;
    static double deadline;
    static string original;

    public static void Run()
    {
        Check(Application.isBatchMode, "Batch mode required");
        EditorSceneManager.OpenScene("Assets/_Game/Res/Scene/Arena/Arena_Scene_StartMenu.unity");
        SessionState.SetBool(Pending, true);
        EditorApplication.EnterPlaymode();
    }

    [InitializeOnLoadMethod]
    static void Register() => EditorApplication.update += Tick;

    static void Tick()
    {
        if (!SessionState.GetBool(Pending, false) || !Application.isPlaying) return;
        int code = 1;
        try
        {
            if (steps == null)
            {
                original = PlayerPrefs.HasKey(Preferences) ? PlayerPrefs.GetString(Preferences) : null;
                deadline = EditorApplication.timeSinceStartup + 100;
                steps = Exercise();
            }
            Check(EditorApplication.timeSinceStartup < deadline, "Timed out");
            if (steps.MoveNext()) return;
            Debug.Log("LOCALIZATION PLAY PASS");
            code = 0;
        }
        catch (Exception e) { Debug.LogException(e); }
        SessionState.SetBool(Pending, false);
        if (original == null) PlayerPrefs.DeleteKey(Preferences);
        else PlayerPrefs.SetString(Preferences, original);
        PlayerPrefs.Save();
        EditorApplication.Exit(code);
    }

    static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException("[Localization] " + message);
    }

    static void CheckCaption(Text label, string key)
    {
        var font = AssetDatabase.LoadAssetAtPath<Font>("Assets/_Game/Res/Font/Common/Common_Font_MaokenShijinHei.ttf");
        Check(label && label.enabled && label.font == font && label.fontStyle == FontStyle.Normal &&
              label.text == Loc.T(key), "Dynamic caption " + key + " in " + Loc.Current);
    }

    static Button Action(MenuSettingsPanel panel, string name) =>
        panel.GetComponentsInChildren<Button>().Single(b => b.name == name);

    static MenuSettingsPanel Preview(Button open, GameLanguage language)
    {
        var saved = GameSettings.Load();
        open.onClick.Invoke();
        var panel = Object.FindAnyObjectByType<MenuSettingsPanel>();
        Action(panel, "游戏性").onClick.Invoke();
        var control = panel.GetComponentsInChildren<SettingsValueSlide>()
            .Single(s => s.transform.parent.name == Loc.Source("settings.language"));
        var next = control.transform.parent.Find("下一项").GetComponent<Button>();
        for (int i = (int)saved.language; i != (int)language; i = (i + 1) % 4)
            next.onClick.Invoke();
        var value = control.transform.Find("当前值").GetComponent<Text>();
        string expected = language switch
        {
            GameLanguage.Simplified => "简体中文",
            GameLanguage.Traditional => "繁體中文",
            GameLanguage.English => "English",
            _ => Loc.T("settings.system", Loc.Resolve(language))
        };
        Check(value.text == expected, "Wrong language selector: " + value.text);
        Check(panel.GetComponentsInChildren<Text>().Any(t => t.text == Loc.T("settings.gameplay", Loc.Resolve(language))),
            "Preview did not update headings");
        Check(GameSettings.Load().language == saved.language && GameSettings.Current.language == saved.language,
            "Draft persisted before save");
        return panel;
    }

    static IEnumerator Exercise()
    {
        yield return null;
        var play = Object.FindAnyObjectByType<StartMenuPlay>();
        var open = play.transform.parent.Find("Settings").GetComponent<Button>();
        var originalLanguage = Loc.Current;
        var cancel = Preview(open, originalLanguage == GameLanguage.English ? GameLanguage.Traditional : GameLanguage.English);
        Action(cancel, "返回").onClick.Invoke();
        Check(Loc.Current == originalLanguage, "Cancel changed the menu language");

        foreach (var language in new[] { GameLanguage.Simplified, GameLanguage.Traditional, GameLanguage.English })
        {
            var panel = Preview(open, language);
            Action(panel, "保存").onClick.Invoke();
            Check(Loc.Current == language && GameSettings.Load().language == language, "Saved language");
            var title = play.transform.Find("Label").GetComponent<Text>();
            CheckCaption(title, "menu.start");
            CheckCaption(open.GetComponentInChildren<Text>(), "menu.settings");
            play.GetComponent<Button>().onClick.Invoke();
            var saves = Object.FindAnyObjectByType<SaveMenu>();
            CheckCaption(saves.trial.GetComponentInChildren<Text>(), "menu.trials");
            CheckCaption(saves.back.GetComponentInChildren<Text>(), "menu.main");
            foreach (var slot in saves.slots)
                CheckCaption(slot.caption, slot.data.activeSelf ? "save.select" : "save.new");
            saves.trial.onClick.Invoke();
            var picker = Object.FindAnyObjectByType<TrialMenu>();
            for (int i = 0; i < picker.cards.Length; i++)
            {
                var trial = TrialLoadout.All[i];
                var card = picker.cards[i];
                Check(card.title.text.Contains(GameText.Weapon(trial.Frame)) &&
                      card.equipment.text.Contains(trial.FormatEquipment(GameText.PartName)), "Trial " + trial.Id);
            }
            picker.back.onClick.Invoke();
            saves.back.onClick.Invoke();
            var row = GameText.PartText(Part.DewCore);
            Check(row.Description(3).Contains("220%") && row.HighlightedDescription(3).Contains("<color="), "Part levels");
            Check(GameText.PartName(Part.DewCore) == (language == GameLanguage.English ? "Dew Shot" :
                language == GameLanguage.Traditional ? "水滴彈" : "水滴弹"), "Cached part text");
            Debug.Log("LOCALE OK " + language);
            yield return null;
        }

        var load = SceneManager.LoadSceneAsync("Arena_Scene_PracticeRange");
        while (!load.isDone) yield return null;
        yield return null;
        var game = Object.FindAnyObjectByType<BattleSession>();
        game.Pause();
        var pause = Object.FindAnyObjectByType<BattlePauseView>();
        while (!pause.actions.interactable) yield return null;
        var settings = Preview(pause.buttons[2], GameLanguage.Traditional);
        Action(settings, "保存").onClick.Invoke();
        CheckCaption(pause.buttons[0].GetComponentInChildren<Text>(true), "pause.resume");
        pause.buttons[0].onClick.Invoke();
        while (!game.Playing) yield return null;
        yield return null;
        Check(game.Hud.GetComponentsInChildren<Text>().Any(t => t.text.StartsWith("總秒傷")), "Range HUD cache");
        var system = PreviewAfterPause(game, GameLanguage.System);
        Action(system, "保存").onClick.Invoke();
        Check(GameSettings.Load().language == GameLanguage.System && Loc.Current == Loc.Resolve(GameLanguage.System), "System mode");
    }

    static MenuSettingsPanel PreviewAfterPause(BattleSession game, GameLanguage language)
    {
        game.Pause();
        var pause = Object.FindAnyObjectByType<BattlePauseView>();
        return Preview(pause.buttons[2], language);
    }
}
