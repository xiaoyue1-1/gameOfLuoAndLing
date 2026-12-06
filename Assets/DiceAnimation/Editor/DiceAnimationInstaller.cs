using System;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

public static class DiceAnimationInstaller
{
    private const string MainScene = "Assets/main.unity";
    private const string PanelName = "DiceRollPanel";
    private const string PreviewName = "DiceAnimationTestPanel";
    private const string ButtonFolder = "Assets/美工素材/UI_Lake/";
    private const string LabelFont = "Assets/TextLibrary/SourceHanSerifCN-Regular-1.otf";

    [MenuItem("Tools/Dice Animation/Install Cloud Route Dice")]
    public static void Install()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("请在停止运行后配置投骰子界面。");

        var scene = EditorSceneManager.GetActiveScene();
        if (Application.isBatchMode && scene.path != MainScene)
            scene = EditorSceneManager.OpenScene(MainScene);
        if (scene.path != MainScene)
            throw new InvalidOperationException("请先打开 Assets/main.unity。");

        GameObject[] roots = scene.GetRootGameObjects();
        Canvas canvas = roots.Single(root => root.name == "Canvas").GetComponent<Canvas>();
        IsCleck gameStart = canvas.GetComponentInChildren<IsCleck>(true);
        SlAndSave saves = roots.SelectMany(root => root.GetComponentsInChildren<SlAndSave>(true)).Single();
        Font font = AssetDatabase.LoadAssetAtPath<Font>(LabelFont);
        if (gameStart == null || font == null)
            throw new InvalidOperationException("主场景缺少开始入口或中文字体。");

        Transform existingPanel = canvas.transform.Find(PanelName) ?? canvas.transform.Find(PreviewName);
        GameObject panel = existingPanel != null ? existingPanel.gameObject : CreatePanel(canvas);
        panel.name = PanelName;
        DiceAnimationPlayer animation = panel.GetComponentInChildren<DiceAnimationPlayer>(true);

        Button button = panel.GetComponentInChildren<Button>(true);
        if (button == null)
            button = CreateButton(panel.transform);
        button.name = "RollDiceButton";
        Text label = ConfigureLabel(button.transform, font);

        if (!panel.TryGetComponent(out DiceRollController controller))
            controller = Undo.AddComponent<DiceRollController>(panel);
        var controllerProperties = new SerializedObject(controller);
        controllerProperties.FindProperty("saves").objectReferenceValue = saves;
        controllerProperties.FindProperty("rollButton").objectReferenceValue = button;
        controllerProperties.FindProperty("buttonLabel").objectReferenceValue = label;
        controllerProperties.ApplyModifiedProperties();

        UpdateButtonListener(button, animation, controller);
        if (animation != null && animation.gameObject != panel)
            Undo.DestroyObjectImmediate(animation.gameObject);
        var startProperties = new SerializedObject(gameStart);
        startProperties.FindProperty("dicePanel").objectReferenceValue = panel;
        startProperties.ApplyModifiedProperties();
        panel.SetActive(false);

        EditorSceneManager.MarkSceneDirty(scene);
        if (!EditorSceneManager.SaveScene(scene))
            throw new InvalidOperationException("主场景未能保存。");

        if (!Application.isBatchMode)
            Selection.activeGameObject = panel;
        Debug.Log("3D tabletop dice installed in Assets/main.unity.");
    }

    private static void UpdateButtonListener(Button button, DiceAnimationPlayer animation, DiceRollController controller)
    {
        Undo.RecordObject(button, "Wire cloud route dice button");
        bool alreadyWired = false;
        for (int index = button.onClick.GetPersistentEventCount() - 1; index >= 0; index--)
        {
            UnityEngine.Object target = button.onClick.GetPersistentTarget(index);
            string method = button.onClick.GetPersistentMethodName(index);
            if (target == animation && method == nameof(DiceAnimationPlayer.Play))
                UnityEventTools.RemovePersistentListener(button.onClick, index);
            else if (target == controller && method == nameof(DiceRollController.RollDice))
                alreadyWired = true;
        }

        if (!alreadyWired)
            UnityEventTools.AddPersistentListener(button.onClick, controller.RollDice);
    }

    private static GameObject CreatePanel(Canvas canvas)
    {
        var panel = new GameObject(PanelName, typeof(RectTransform));
        Undo.RegisterCreatedObjectUndo(panel, "Install cloud route dice");
        panel.transform.SetParent(canvas.transform, false);
        RectTransform rectangle = panel.GetComponent<RectTransform>();
        rectangle.anchorMin = new Vector2(1f, 0f);
        rectangle.anchorMax = rectangle.anchorMin;
        rectangle.pivot = rectangle.anchorMin;
        rectangle.sizeDelta = new Vector2(224f, 260f);
        rectangle.anchoredPosition = new Vector2(-32f, 32f);
        return panel;
    }

    private static Button CreateButton(Transform panel)
    {
        var button = new GameObject("RollDiceButton", typeof(RectTransform), typeof(Image), typeof(Button));
        button.transform.SetParent(panel, false);
        RectTransform rectangle = button.GetComponent<RectTransform>();
        rectangle.anchorMin = new Vector2(0.5f, 0f);
        rectangle.anchorMax = rectangle.anchorMin;
        rectangle.pivot = rectangle.anchorMin;
        rectangle.anchoredPosition = Vector2.zero;
        rectangle.sizeDelta = new Vector2(208f, 56f);

        Image image = button.GetComponent<Image>();
        image.sprite = AssetDatabase.LoadAssetAtPath<Sprite>(ButtonFolder + "button_normal.png");
        image.type = Image.Type.Sliced;
        Button selectable = button.GetComponent<Button>();
        selectable.targetGraphic = image;
        selectable.transition = Selectable.Transition.SpriteSwap;
        selectable.spriteState = new SpriteState
        {
            highlightedSprite = AssetDatabase.LoadAssetAtPath<Sprite>(ButtonFolder + "button_highlighted.png"),
            pressedSprite = AssetDatabase.LoadAssetAtPath<Sprite>(ButtonFolder + "button_pressed.png"),
            disabledSprite = AssetDatabase.LoadAssetAtPath<Sprite>(ButtonFolder + "button_disabled.png")
        };
        selectable.navigation = new Navigation { mode = Navigation.Mode.None };
        return selectable;
    }

    private static Text ConfigureLabel(Transform button, Font font)
    {
        Transform existingLabel = button.Find("Label");
        GameObject label = existingLabel != null ? existingLabel.gameObject : new GameObject("Label", typeof(RectTransform));
        label.transform.SetParent(button, false);
        if (label.TryGetComponent(out TMP_Text oldLabel))
            Undo.DestroyObjectImmediate(oldLabel);
        if (!label.TryGetComponent(out Text text))
            text = Undo.AddComponent<Text>(label);

        RectTransform rectangle = text.rectTransform;
        rectangle.anchorMin = Vector2.zero;
        rectangle.anchorMax = Vector2.one;
        rectangle.offsetMin = new Vector2(8f, 4f);
        rectangle.offsetMax = new Vector2(-8f, -4f);
        text.font = font;
        text.text = "投骰子";
        text.fontSize = 25;
        text.alignment = TextAnchor.MiddleCenter;
        text.color = new Color32(39, 59, 76, 255);
        text.raycastTarget = false;
        return text;
    }

}
