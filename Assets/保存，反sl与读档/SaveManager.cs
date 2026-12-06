using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class SaveManager : MonoBehaviour
{
    private const int SlotsPerPage = 4;
    private const int PageCount = (SlAndSave.SlotCount + SlotsPerPage - 1) / SlotsPerPage;
    private static readonly Color Paper = new Color32(252, 246, 242, 255);
    private static readonly Color Ink = new Color32(48, 47, 76, 255);
    private static readonly Color Muted = new Color32(98, 101, 127, 255);
    private static readonly Color Lilac = new Color32(226, 222, 244, 255);
    private static readonly Color Accent = new Color32(86, 79, 134, 255);
    private static readonly Color Gold = new Color32(217, 170, 128, 255);
    private static readonly Color Red = new Color32(150, 63, 84, 255);

    [SerializeField] private SlAndSave saves;
    [SerializeField] private IsCleck titleMenu;
    [SerializeField] private Font font;
    [SerializeField] private Sprite skyArtwork;

    private enum Mode { Load, Save }

    private sealed class SlotRow
    {
        public Button Button;
        public Image Highlight;
        public Text Number;
        public Text Title;
        public Text Date;
        public Text Status;
    }

    private readonly SlotRow[] rows = new SlotRow[SlotsPerPage];
    private readonly SlAndSave.SlotInfo[] slotInfo = new SlAndSave.SlotInfo[SlAndSave.SlotCount];
    private GameObject pageRoot;
    private Canvas canvas;
    private CanvasGroup pageControls;
    private GameObject dialog;
    private Button loadTab, saveTab, closeButton, previousPage, nextPage, primary, delete;
    private Button cancel, confirm;
    private Text pageNumber, detailsTitle, detailsStatus, time, progress, message, previewLabel;
    private Text primaryLabel, dialogTitle, dialogBody, confirmLabel;
    private RectTransform progressFill;
    private RawImage preview;
    private AspectRatioFitter previewAspect;
    private Image fallbackArtwork;
    private Texture2D previewTexture;
    private GameObject previousFocus, dialogFocus;
    private Action confirmAction;
    private Mode mode;
    private int page;
    private int selectedSlot;
    private bool inGame;
    private bool capturing;

    public void OpenFromTitle() => Open(false);
    public void OpenInGame() => Open(true);

    private void Open(bool gameplay)
    {
        if (saves == null || (pageRoot != null && pageRoot.activeSelf))
            return;

        if (pageRoot == null)
            BuildPage();

        inGame = gameplay;
        mode = gameplay ? Mode.Save : Mode.Load;
        ReadSlots();
        selectedSlot = gameplay && saves.ActiveSlot != 0 ? saves.ActiveSlot : PreferredSlot();
        page = (selectedSlot - 1) / SlotsPerPage;
        previousFocus = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
        pageRoot.SetActive(true);
        Refresh("");
        Focus(rows[(selectedSlot - 1) % SlotsPerPage].Button.gameObject);
    }

    private void Update()
    {
        if (pageRoot == null || !pageRoot.activeSelf || capturing || !Input.GetKeyDown(KeyCode.Escape))
            return;

        if (dialog.activeSelf)
            DismissDialog();
        else
            Close();
    }

    private void OnDestroy()
    {
        ClearPreview();
        if (pageRoot != null)
            Destroy(pageRoot);
    }

    private void Close()
    {
        if (capturing)
            return;

        ClearPreview();
        pageRoot.SetActive(false);
        Focus(previousFocus);
    }

    private void ReadSlots()
    {
        for (int slot = 1; slot <= SlAndSave.SlotCount; slot++)
            slotInfo[slot - 1] = saves.ReadSlot(slot);
    }

    private int PreferredSlot()
    {
        int recent = 0;
        int empty = 0;
        for (int slot = 1; slot <= SlAndSave.SlotCount; slot++)
        {
            SlAndSave.SlotInfo info = slotInfo[slot - 1];
            if (info.State == SlAndSave.SlotState.Ready &&
                (recent == 0 || info.LastWriteUtc > slotInfo[recent - 1].LastWriteUtc))
                recent = slot;
            if (empty == 0 && info.State == SlAndSave.SlotState.Empty)
                empty = slot;
        }
        return mode == Mode.Save && empty != 0 ? empty : recent != 0 ? recent : 1;
    }

    private void Refresh(string notice)
    {
        int first = page * SlotsPerPage + 1;
        for (int rowIndex = 0; rowIndex < rows.Length; rowIndex++)
        {
            int slot = first + rowIndex;
            SlotRow row = rows[rowIndex];
            row.Button.gameObject.SetActive(slot <= SlAndSave.SlotCount);
            if (slot > SlAndSave.SlotCount)
                continue;

            SlAndSave.SlotInfo info = slotInfo[slot - 1];
            bool selected = selectedSlot == slot;
            SetButtonColor(row.Button, selected ? Lilac : new Color32(246, 239, 243, 255));
            row.Highlight.enabled = selected;
            row.Number.text = slot.ToString("00");
            row.Title.text = SlotTitle(info);
            row.Date.text = info.LastWriteUtc == default ? "—" : FormatTime(info.LastWriteUtc);
            row.Status.text = slot == saves.ActiveSlot ? "当前" : StateText(info.State);
            row.Status.color = info.State == SlAndSave.SlotState.Invalid ? Red : Accent;
        }

        SlAndSave.SlotInfo current = slotInfo[selectedSlot - 1];
        previousPage.interactable = page > 0;
        nextPage.interactable = page < PageCount - 1;
        pageNumber.text = $"第 {page + 1} / {PageCount} 页";
        saveTab.gameObject.SetActive(inGame);
        SetTab(loadTab, mode == Mode.Load);
        SetTab(saveTab, mode == Mode.Save);
        detailsTitle.text = SlotTitle(current);
        detailsStatus.text = $"档案 {selectedSlot:00}    /    {StateText(current.State)}";
        time.text = current.LastWriteUtc == default ? "—" : FormatTime(current.LastWriteUtc);
        progress.text = current.RouteStep >= 0 ? $"{current.RouteStep} / {current.RouteLength} 格" : "—";
        progressFill.anchorMax = new Vector2(current.RouteLength > 0
            ? (float)current.RouteStep / current.RouteLength : 0f, 1f);
        bool canWrite = current.State != SlAndSave.SlotState.Unavailable;
        primary.interactable = mode == Mode.Save ? inGame && canWrite : current.State == SlAndSave.SlotState.Ready;
        primaryLabel.text = mode == Mode.Load ? "读取存档" :
            current.State == SlAndSave.SlotState.Empty ? "保存到此槽" : "覆盖存档";
        delete.interactable = canWrite && current.State != SlAndSave.SlotState.Empty;
        message.text = notice.Length > 0 ? notice : mode == Mode.Save
            ? "保存当前进度与游戏画面" : "选择档案以查看进度";
        RefreshPreview(current);
        SetPageNavigation();
    }

    private void RefreshPreview(SlAndSave.SlotInfo info)
    {
        ClearPreview();
        byte[] bytes = info.State == SlAndSave.SlotState.Ready ? saves.ReadPreview(selectedSlot, info) : null;
        if (bytes != null)
        {
            var texture = new Texture2D(2, 2, TextureFormat.RGB24, false);
            if (texture.LoadImage(bytes, true))
            {
                previewTexture = texture;
                preview.texture = texture;
                previewAspect.aspectRatio = (float)texture.width / texture.height;
                preview.enabled = true;
            }
            else
                Destroy(texture);
        }
        fallbackArtwork.enabled = previewTexture == null && skyArtwork != null;
        previewLabel.text = previewTexture != null ? "存档画面" : info.State == SlAndSave.SlotState.Ready
            ? "无存档截图" : "暂无游戏画面";
    }

    private void ClearPreview()
    {
        if (preview != null)
        {
            preview.texture = null;
            preview.enabled = false;
        }
        if (previewTexture != null)
            Destroy(previewTexture);
        previewTexture = null;
    }

    private void SelectRow(int row)
    {
        selectedSlot = page * SlotsPerPage + row + 1;
        Refresh("");
    }

    private void SwitchPage(int direction)
    {
        int next = page + direction;
        if (next < 0 || next >= PageCount)
            return;

        page = next;
        ReadSlots();
        SelectRow(0);
        Focus(rows[0].Button.gameObject);
    }

    private void SwitchMode(Mode next)
    {
        mode = next;
        Refresh("");
    }

    private void PrimaryAction()
    {
        int slot = selectedSlot;
        if (mode == Mode.Save)
        {
            if (slotInfo[slot - 1].State == SlAndSave.SlotState.Empty)
                StartCoroutine(SaveWithScreenshot(slot, false));
            else
                Ask("覆盖存档", $"档案 {slot:00} 的进度和截图将被替换，是否继续？",
                    "确认覆盖", () => StartCoroutine(SaveWithScreenshot(slot, true)));
        }
        else if (inGame)
            Ask("读取存档", $"将载入档案 {slot:00}，本次未保存的进度会丢失，是否继续？",
                "确认读取", () => Load(slot));
        else
            Load(slot);
    }

    private IEnumerator SaveWithScreenshot(int slot, bool overwrite)
    {
        capturing = true;
        canvas.enabled = false;
        Focus(null);
        yield return new WaitForEndOfFrame();

        bool success = false;
        try
        {
            success = saves.TrySaveSlot(slot, overwrite, CapturePreview());
        }
        catch (Exception exception)
        {
            Debug.LogWarning("存档截图失败: " + exception.Message, this);
        }
        finally
        {
            canvas.enabled = true;
            capturing = false;
        }
        ReadSlots();
        Refresh(success ? $"已保存到档案 {slot:00}" : "未能完成保存，原有档案未被覆盖");
        Focus(rows[(selectedSlot - 1) % SlotsPerPage].Button.gameObject);
    }

    private static byte[] CapturePreview()
    {
        Texture2D frame = null;
        Texture2D thumbnail = null;
        RenderTexture output = null;
        RenderTexture previous = RenderTexture.active;
        try
        {
            frame = ScreenCapture.CaptureScreenshotAsTexture();
            if (frame == null || frame.width < 1 || frame.height < 1)
                return null;

            float scale = Mathf.Min(1f, 640f / frame.width, 360f / frame.height);
            int width = Mathf.Max(1, Mathf.RoundToInt(frame.width * scale));
            int height = Mathf.Max(1, Mathf.RoundToInt(frame.height * scale));
            output = RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.ARGB32);
            frame.filterMode = FilterMode.Bilinear;
            Graphics.Blit(frame, output);
            RenderTexture.active = output;
            thumbnail = new Texture2D(width, height, TextureFormat.RGB24, false);
            thumbnail.ReadPixels(new Rect(0, 0, width, height), 0, 0, false);
            return thumbnail.EncodeToJPG(85);
        }
        finally
        {
            RenderTexture.active = previous;
            if (output != null)
                RenderTexture.ReleaseTemporary(output);
            if (thumbnail != null)
                Destroy(thumbnail);
            if (frame != null)
                Destroy(frame);
        }
    }

    private void Load(int slot)
    {
        if (saves.TryLoadSlot(slot))
        {
            Close();
            if (!inGame && titleMenu != null)
                titleMenu.OnButtonClick();
        }
        else
        {
            ReadSlots();
            Refresh("无法读取该档案，当前进度未改变");
            Focus(rows[(selectedSlot - 1) % SlotsPerPage].Button.gameObject);
        }
    }

    private void ConfirmDeletion()
    {
        int slot = selectedSlot;
        Ask("删除存档", $"档案 {slot:00} 及其截图将永久删除，是否继续？", "确认删除", () =>
        {
            bool success = saves.TryDeleteSlot(slot);
            ReadSlots();
            Refresh(success ? $"已删除档案 {slot:00}" : "无法删除该档案");
            Focus(rows[(selectedSlot - 1) % SlotsPerPage].Button.gameObject);
        });
    }

    private void Ask(string title, string body, string action, Action callback)
    {
        dialogFocus = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
        confirmAction = callback;
        dialogTitle.text = title;
        dialogBody.text = body;
        confirmLabel.text = action;
        pageControls.interactable = false;
        dialog.SetActive(true);
        LinkNavigation(new[] { cancel, confirm });
        Focus(cancel.gameObject);
    }

    private void DismissDialog()
    {
        confirmAction = null;
        dialog.SetActive(false);
        pageControls.interactable = true;
        Focus(dialogFocus);
    }

    private void SetPageNavigation()
    {
        var controls = new List<Button> { loadTab, saveTab, closeButton };
        foreach (SlotRow row in rows)
            controls.Add(row.Button);
        controls.AddRange(new[] { previousPage, nextPage, delete, primary });
        controls.RemoveAll(button => !button.gameObject.activeInHierarchy || !button.interactable);
        LinkNavigation(controls);
    }

    private static void LinkNavigation(IList<Button> controls)
    {
        for (int index = 0; index < controls.Count; index++)
        {
            Button previous = controls[(index + controls.Count - 1) % controls.Count];
            Button next = controls[(index + 1) % controls.Count];
            controls[index].navigation = new Navigation
            {
                mode = Navigation.Mode.Explicit,
                selectOnUp = previous,
                selectOnLeft = previous,
                selectOnDown = next,
                selectOnRight = next
            };
        }
    }

    private static void Focus(GameObject target)
    {
        if (EventSystem.current != null)
            EventSystem.current.SetSelectedGameObject(target != null && target.activeInHierarchy ? target : null);
    }

    private static string SlotTitle(SlAndSave.SlotInfo info)
    {
        return info.State == SlAndSave.SlotState.Ready && !string.IsNullOrWhiteSpace(info.Name) ? info.Name :
            info.State == SlAndSave.SlotState.Ready ? "云路旅程" : StateText(info.State);
    }

    private static string StateText(SlAndSave.SlotState state)
    {
        switch (state)
        {
            case SlAndSave.SlotState.Ready: return "已存档";
            case SlAndSave.SlotState.Invalid: return "损坏或不兼容";
            case SlAndSave.SlotState.Unavailable: return "无法访问";
            default: return "空档案";
        }
    }

    private static string FormatTime(DateTime utc)
    {
        return utc.ToLocalTime().ToString("yyyy-MM-dd  HH:mm", CultureInfo.InvariantCulture);
    }

    private void BuildPage()
    {
        pageRoot = new GameObject("Cloud Route Archive", typeof(RectTransform), typeof(Canvas),
            typeof(CanvasScaler), typeof(GraphicRaycaster));
        pageRoot.SetActive(false);
        canvas = pageRoot.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 200;
        CanvasScaler scaler = pageRoot.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Shrink;
        scaler.referenceResolution = new Vector2(1280, 720);

        RectTransform root = (RectTransform)pageRoot.transform;
        Stretch(Panel(root, "Backdrop", new Color32(27, 24, 51, 184), true).rectTransform);
        RectTransform frame = Panel(root, "Archive Frame", Accent).rectTransform;
        Center(frame, 1168, 652);
        pageControls = frame.gameObject.AddComponent<CanvasGroup>();
        RectTransform sheet = Box(frame, "Paper", Paper, 3, 3, 1162, 646);
        Box(sheet, "Header Rule", Gold, 32, 24, 52, 3);
        Label(sheet, "Eyebrow", "云 路 旅 行 记 录", 15, Accent, 94, 13, 330, 26);
        Label(sheet, "Title", "旅程档案", 38, Ink, 32, 39, 400, 53);
        closeButton = ActionButton(sheet, "Close", "返回  Esc", 999, 29, 131, 43, Lilac, Ink, Close, out _);
        loadTab = ActionButton(sheet, "Load Tab", "读取档案", 32, 99, 169, 38, Lilac, Ink,
            () => SwitchMode(Mode.Load), out _);
        saveTab = ActionButton(sheet, "Save Tab", "保存旅程", 210, 99, 169, 38, Lilac, Ink,
            () => SwitchMode(Mode.Save), out _);
        Box(sheet, "Header Divider", Lilac, 32, 146, 1098, 2);

        for (int index = 0; index < rows.Length; index++)
        {
            int rowIndex = index;
            int top = 162 + index * 91;
            Button button = ActionButton(sheet, "Slot " + index, "", 32, top, 382, 82, Lilac, Ink,
                () => SelectRow(rowIndex), out _);
            RectTransform row = (RectTransform)button.transform;
            rows[index] = new SlotRow
            {
                Button = button,
                Highlight = Box(row, "Selected", Accent, 0, 0, 5, 82).GetComponent<Image>(),
                Number = Label(row, "Slot Number", "", 27, Accent, 17, 0, 49, 82, TextAnchor.MiddleCenter),
                Title = Label(row, "Slot Title", "", 21, Ink, 81, 9, 188, 33),
                Date = Label(row, "Slot Date", "", 16, Muted, 81, 43, 215, 27),
                Status = Label(row, "Slot State", "", 15, Accent, 261, 9, 103, 33, TextAnchor.MiddleRight)
            };
            Box(row, "Divider", new Color32(198, 189, 217, 255), 69, 17, 1, 48);
        }

        RectTransform detail = Box(sheet, "Selected Archive", new Color32(235, 232, 246, 255), 432, 162, 698, 355);
        RectTransform matte = Box(detail, "Screenshot Frame", new Color32(48, 45, 74, 255), 16, 16, 452, 255);
        fallbackArtwork = Panel(matte, "Placeholder Sky", new Color32(187, 183, 214, 255));
        fallbackArtwork.sprite = skyArtwork;
        Stretch(fallbackArtwork.rectTransform);
        preview = Add<RawImage>(matte, "Saved Screenshot");
        preview.raycastTarget = false;
        Stretch(preview.rectTransform);
        previewAspect = preview.gameObject.AddComponent<AspectRatioFitter>();
        previewAspect.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
        Box(matte, "Capture Tag", new Color32(44, 40, 67, 225), 10, 10, 134, 27);
        previewLabel = Label(matte, "Capture State", "", 14, Color.white, 10, 10, 134, 27, TextAnchor.MiddleCenter);
        detailsStatus = Label(detail, "Archive State", "", 15, Accent, 489, 20, 193, 27);
        detailsTitle = Label(detail, "Archive Title", "", 26, Ink, 489, 50, 193, 44);
        Box(detail, "Detail Rule", new Color32(194, 185, 218, 255), 489, 108, 190, 1);
        Label(detail, "Saved At Label", "存档时间", 16, Muted, 489, 129, 190, 25);
        time = Label(detail, "Saved At", "", 17, Ink, 489, 155, 190, 33);
        Label(detail, "Progress Label", "云路进度", 16, Muted, 489, 202, 188, 24);
        progress = Label(detail, "Progress", "", 20, Ink, 489, 224, 186, 27);
        RectTransform track = Box(detail, "Progress Track", new Color32(200, 193, 220, 255), 489, 259, 190, 6);
        progressFill = Panel(track, "Progress Fill", Accent).rectTransform;
        Stretch(progressFill);
        Box(detail, "Action Rule", new Color32(194, 185, 218, 255), 16, 285, 666, 1);
        delete = ActionButton(detail, "Delete", "删除档案", 348, 298, 142, 41,
            new Color32(242, 220, 224, 255), Red, ConfirmDeletion, out _);
        primary = ActionButton(detail, "Primary", "", 502, 298, 180, 41,
            Accent, Color.white, PrimaryAction, out primaryLabel);

        previousPage = ActionButton(sheet, "Previous Page", "上一页", 32, 535, 105, 38,
            Lilac, Ink, () => SwitchPage(-1), out _);
        nextPage = ActionButton(sheet, "Next Page", "下一页", 309, 535, 105, 38,
            Lilac, Ink, () => SwitchPage(1), out _);
        pageNumber = Label(sheet, "Page Number", "", 17, Accent, 137, 535, 172, 38, TextAnchor.MiddleCenter);
        message = Label(sheet, "Status", "", 18, Accent, 432, 535, 698, 38);
        Box(sheet, "Footer Rule", Lilac, 32, 593, 1098, 1);
        Label(sheet, "Footer", $"本机手动存档   /   共 {SlAndSave.SlotCount} 个档案槽", 15, Muted, 32, 603, 500, 28);

        Image shield = Panel(root, "Confirmation Backdrop", new Color32(26, 20, 45, 191), true);
        dialog = shield.gameObject;
        Stretch(shield.rectTransform);
        RectTransform modal = Panel(shield.rectTransform, "Confirmation", Accent).rectTransform;
        Center(modal, 528, 244);
        RectTransform modalPaper = Box(modal, "Confirmation Paper", Paper, 3, 3, 522, 238);
        Box(modalPaper, "Confirmation Accent", Gold, 24, 19, 44, 3);
        dialogTitle = Label(modalPaper, "Confirmation Title", "", 30, Ink, 24, 26, 474, 45);
        dialogBody = Label(modalPaper, "Confirmation Text", "", 21, Ink, 24, 78, 474, 67);
        dialogBody.horizontalOverflow = HorizontalWrapMode.Wrap;
        cancel = ActionButton(modalPaper, "Cancel", "取消", 187, 170, 143, 44, Lilac, Ink, DismissDialog, out _);
        confirm = ActionButton(modalPaper, "Confirm", "", 344, 170, 154, 44, Red, Color.white, () =>
        {
            Action callback = confirmAction;
            DismissDialog();
            callback?.Invoke();
        }, out confirmLabel);
        dialog.SetActive(false);
    }

    private Button ActionButton(RectTransform parent, string name, string caption, float left, float top,
        float width, float height, Color background, Color foreground, Action click, out Text label)
    {
        Image surface = Panel(parent, name, Color.white, true);
        Place(surface.rectTransform, left, top, width, height);
        Button button = surface.gameObject.AddComponent<Button>();
        button.targetGraphic = surface;
        SetButtonColor(button, background);
        button.onClick.AddListener(() => click());
        label = Label(surface.rectTransform, "Caption", caption, 18, foreground, 0, 0, width, height, TextAnchor.MiddleCenter);
        label.enabled = caption.Length != 0 || name == "Primary" || name == "Confirm";
        return button;
    }

    private static void SetButtonColor(Button button, Color background)
    {
        button.colors = new ColorBlock
        {
            normalColor = background,
            highlightedColor = Color.Lerp(background, Accent, 0.17f),
            selectedColor = Color.Lerp(background, Accent, 0.26f),
            pressedColor = Color.Lerp(background, Ink, 0.28f),
            disabledColor = Color.Lerp(background, new Color32(209, 204, 214, 255), 0.78f),
            colorMultiplier = 1f,
            fadeDuration = 0.09f
        };
    }

    private static void SetTab(Button button, bool selected)
    {
        SetButtonColor(button, selected ? Accent : Lilac);
        button.GetComponentInChildren<Text>(true).color = selected ? Color.white : Ink;
    }

    private Text Label(RectTransform parent, string name, string value, int size, Color color,
        float left, float top, float width, float height, TextAnchor alignment = TextAnchor.MiddleLeft)
    {
        Text label = Add<Text>(parent, name);
        Place(label.rectTransform, left, top, width, height);
        label.font = font != null ? font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        label.text = value;
        label.fontSize = size;
        label.alignment = alignment;
        label.color = color;
        label.raycastTarget = false;
        label.supportRichText = false;
        label.horizontalOverflow = HorizontalWrapMode.Wrap;
        label.verticalOverflow = VerticalWrapMode.Truncate;
        return label;
    }

    private static RectTransform Box(RectTransform parent, string name, Color color, float left, float top,
        float width, float height)
    {
        RectTransform rectangle = Panel(parent, name, color).rectTransform;
        Place(rectangle, left, top, width, height);
        return rectangle;
    }

    private static Image Panel(RectTransform parent, string name, Color color, bool raycast = false)
    {
        Image image = Add<Image>(parent, name);
        image.color = color;
        image.raycastTarget = raycast;
        return image;
    }

    private static GraphicType Add<GraphicType>(RectTransform parent, string name) where GraphicType : Graphic
    {
        var element = new GameObject(name, typeof(RectTransform), typeof(GraphicType)) { layer = parent.gameObject.layer };
        element.transform.SetParent(parent, false);
        return element.GetComponent<GraphicType>();
    }

    private static void Stretch(RectTransform rectangle)
    {
        rectangle.anchorMin = Vector2.zero;
        rectangle.anchorMax = Vector2.one;
        rectangle.offsetMin = rectangle.offsetMax = Vector2.zero;
    }

    private static void Center(RectTransform rectangle, float width, float height)
    {
        rectangle.anchorMin = rectangle.anchorMax = rectangle.pivot = Vector2.one * 0.5f;
        rectangle.anchoredPosition = Vector2.zero;
        rectangle.sizeDelta = new Vector2(width, height);
    }

    private static void Place(RectTransform rectangle, float left, float top, float width, float height)
    {
        rectangle.anchorMin = rectangle.anchorMax = rectangle.pivot = Vector2.up;
        rectangle.anchoredPosition = new Vector2(left, -top);
        rectangle.sizeDelta = new Vector2(width, height);
    }
}
