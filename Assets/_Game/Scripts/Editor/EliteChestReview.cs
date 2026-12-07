using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using S.Battle;
using S.Battle.UI;
using S.Core;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

public static class EliteChestReview
{
    const string Armed = "EliteChestReview.Armed";
    static IEnumerator routine;
    const BindingFlags Instance = BindingFlags.Instance | BindingFlags.NonPublic;

    public static void Run()
    {
        if (!Application.isBatchMode) throw new InvalidOperationException("Run in a batch editor");
        EditorSceneManager.OpenScene("Assets/_Game/Res/Scene/Arena/Arena_Scene_Map01.unity");
        SessionState.SetBool(Armed, true);
        EditorApplication.EnterPlaymode();
    }

    [InitializeOnLoadMethod]
    static void Register() => EditorApplication.update += Tick;

    static void Tick()
    {
        if (!Application.isPlaying || !SessionState.GetBool(Armed, false)) return;
        try
        {
            routine ??= CheckFlow();
            if (routine.MoveNext()) return;
            Debug.Log("ELITE CHEST REVIEW PASS");
            SessionState.SetBool(Armed, false);
            EditorApplication.Exit(0);
        }
        catch (Exception error)
        {
            Debug.LogException(error);
            SessionState.SetBool(Armed, false);
            EditorApplication.Exit(1);
        }
    }

    static IEnumerator CheckFlow()
    {
        yield return null;
        var game = Object.FindAnyObjectByType<BattleSession>();
        game.enabled = false;
        var chest = typeof(BattleSession).GetMethod("OpenChestReward", Instance);
        UnityEngine.Random.InitState(14);
        var first = game.Run.Equipment;
        for (int i = 1; i < first.Length; i++) first[i] = new ChainItem(Part.Amplifier);
        chest.Invoke(game, new object[] { 0, null });
        game.Choose(4);
        game.Choose(1);
        typeof(BattleSession).GetMethod("ConfirmChest", Instance).Invoke(game, null);
        if (!game.Playing) throw new Exception("Confirmed reward did not close the chest");
        chest.Invoke(game, new object[] { 0, null });
        var wait = Time.realtimeSinceStartup + 2;
        while (Time.realtimeSinceStartup < wait) yield return null;
        var view = Object.FindAnyObjectByType<EliteChestView>();
        var choices = view.GetComponentInChildren<BattleItemChoiceView>();
        var accept = choices.transform.Find("ConfirmChest").GetComponent<Button>();
        var cards = choices.GetComponentsInChildren<Button>().Where(button =>
            button.name.StartsWith("Card_")).ToArray();
        if (cards.Length != 5 || accept.interactable) throw new Exception("Invalid initial selection");
        int free = game.Run.FreeBagSlots;
        cards[1].onClick.Invoke();
        cards[1].onClick.Invoke();
        cards[0].onClick.Invoke();
        if (accept.interactable) throw new Exception("One selection enabled confirmation");
        cards[4].onClick.Invoke();
        if (!accept.interactable || game.Run.FreeBagSlots != free) throw new Exception("Selection granted a reward early");
        wait = Time.realtimeSinceStartup + .2f;
        while (Time.realtimeSinceStartup < wait) yield return null;
        Capture("EliteChest");
        accept.onClick.Invoke();
        for (int i = 0; i < 4; i++) yield return null;
        view.GetComponentsInChildren<Button>().First(b => b.name == "返回宝箱").onClick.Invoke();
        for (int i = 0; i < 4; i++) yield return null;
        choices = view.GetComponentInChildren<BattleItemChoiceView>();
        accept = choices.transform.Find("ConfirmChest").GetComponent<Button>();
        if (!accept.interactable || game.Run.FreeBagSlots != free) throw new Exception("Cancel lost selection or granted a reward");
        accept.onClick.Invoke();
        for (int i = 0; i < 4; i++) yield return null;
        Capture("WeaponReplacement");
        view.GetComponentsInChildren<Button>().First(b => b.name == "替换").onClick.Invoke();
        var all = game.Run.Equipment.Concat(game.Run.Bag).ToArray();
        if (first.Any(item => item != null && all.Count(x => ReferenceEquals(x,item)) != 1))
            throw new Exception("Replacement lost a part or transferred it twice");
        if (!game.Playing) throw new Exception("Second chest did not close");
    }

    static void Capture(string name)
    {
        var view = Object.FindAnyObjectByType<EliteChestView>();
        var canvas = view.GetComponentInParent<Canvas>().rootCanvas;
        var camera = Camera.main;
        var cameraObject = new GameObject("Screenshot UI camera");
        var uiCamera = cameraObject.AddComponent<Camera>();
        uiCamera.enabled = false;
        uiCamera.orthographic = true;
        uiCamera.clearFlags = CameraClearFlags.Depth;
        uiCamera.farClipPlane = 30;
        uiCamera.transform.position = new Vector3(0, -8000, 0);
        var mode = canvas.renderMode;
        var priorCamera = canvas.worldCamera;
        float priorScale = canvas.scaleFactor;
        float priorPlane = canvas.planeDistance;
        var priorTarget = camera.targetTexture;
        var active = RenderTexture.active;
        var target = RenderTexture.GetTemporary(1600,900,24);
        var pixels = new Texture2D(1600,900,TextureFormat.RGB24,false);
        try
        {
            camera.targetTexture = target;
            camera.Render();
            uiCamera.targetTexture = target;
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = uiCamera;
            canvas.planeDistance = 10;
            canvas.scaleFactor = 1;
            foreach (var label in canvas.GetComponentsInChildren<Text>()) label.SetAllDirty();
            Canvas.ForceUpdateCanvases();
            view.SendMessage("LateUpdate");
            Canvas.ForceUpdateCanvases();
            uiCamera.Render();
            RenderTexture.active = target;
            pixels.ReadPixels(new Rect(0,0,1600,900),0,0);
            pixels.Apply();
            string dir = "workspace/Shots/EliteChest";
            Directory.CreateDirectory(dir);
            File.WriteAllBytes(Path.Combine(dir,name+".png"),pixels.EncodeToPNG());
        }
        finally
        {
            camera.targetTexture = priorTarget;
            RenderTexture.active = active;
            canvas.worldCamera = priorCamera;
            canvas.renderMode = mode;
            canvas.scaleFactor = priorScale;
            canvas.planeDistance = priorPlane;
            uiCamera.targetTexture = null;
            Object.Destroy(cameraObject);
            RenderTexture.ReleaseTemporary(target);
            Object.Destroy(pixels);
        }
    }
}
