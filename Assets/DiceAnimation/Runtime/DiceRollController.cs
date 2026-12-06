using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class DiceRollController : MonoBehaviour
{
    [SerializeField] private SlAndSave saves;
    [SerializeField] private Button rollButton;
    [SerializeField] private Text buttonLabel;
    [SerializeField] private Button saveMenuButton;
    [SerializeField, Min(0f)] private float tabletopResultSeconds = 1.2f;

    private Coroutine turn;
    private DiceTablePresentation table;
    private bool walking;

    private void OnEnable()
    {
        if (saves == null || rollButton == null || buttonLabel == null)
        {
            Debug.LogError("投骰子界面未配置完整。", this);
            enabled = false;
            return;
        }

        saves.DataLoaded += OnDataLoaded;
        DiceAnimationPlayer legacyPreview = GetComponentInChildren<DiceAnimationPlayer>(true);
        if (legacyPreview != null && legacyPreview.gameObject != gameObject)
            legacyPreview.gameObject.SetActive(false);
        RefreshButton();
    }

    private void OnDisable()
    {
        if (saves != null)
            saves.DataLoaded -= OnDataLoaded;
        if (walking && saves != null && saves.RouteMap != null)
            saves.RouteMap.RestorePlayerToCurrentNode();
        CancelTurn();
    }

    public void RollDice()
    {
        if (!isActiveAndEnabled || turn != null)
            return;

        CloudRouteMap route = saves.RouteMap;
        if (route == null || !route.CanAdvance)
            return;

        turn = StartCoroutine(PlayTurn(route));
        if (saveMenuButton != null)
            saveMenuButton.interactable = false;
    }

    private IEnumerator PlayTurn(CloudRouteMap route)
    {
        var endOfFrame = new WaitForEndOfFrame();
        yield return endOfFrame;

        try
        {
            int guidedTotal = route.GuidedRollTotal;
            Texture2D screenshot = CaptureTabletopFrame();
            if (screenshot == null)
            {
                Debug.LogWarning("无法获取桌面截图，已取消本次投掷。", this);
                yield break;
            }

            table = new DiceTablePresentation();
            if (!table.Open(screenshot, buttonLabel.font, guidedTotal > 0))
            {
                Debug.LogWarning("无法初始化 3D 骰子桌面，已取消本次投掷。", this);
                yield break;
            }

            yield return endOfFrame;
            table.Show();
            if (EventSystem.current != null)
                EventSystem.current.SetSelectedGameObject(null);
            yield return endOfFrame;

            yield return guidedTotal > 0
                ? table.ThrowGuidedDice(guidedTotal)
                : table.ThrowDice(saves.CreateDiceRandom());
            int steps = table.Steps;
            yield return new WaitForSecondsRealtime(tabletopResultSeconds);
            yield return table.BlendToMap();
            CloseTable();

            if (steps > 0 && route != null && route.CanAdvance)
            {
                walking = true;
                rollButton.interactable = false;
                buttonLabel.text = "移动中";
                yield return route.WalkForward(steps);
            }
        }
        finally
        {
            CloseTable();
            turn = null;
            walking = false;
            if (isActiveAndEnabled)
                RefreshButton();
        }
    }

    private static Texture2D CaptureTabletopFrame()
    {
        int width = Screen.width;
        int height = Screen.height;
        if (width <= 0 || height <= 0)
            return null;

        var screenshot = new Texture2D(width, height, TextureFormat.RGB24, mipChain: false, linear: false)
        {
            name = "Dice Table Screen Capture"
        };
        try
        {
            screenshot.ReadPixels(new Rect(0f, 0f, width, height), 0, 0, recalculateMipMaps: false);
            screenshot.Apply(updateMipmaps: false, makeNoLongerReadable: true);
            return screenshot;
        }
        catch
        {
            Destroy(screenshot);
            throw;
        }
    }

    private void OnDataLoaded(SlAndSave.savedata data)
    {
        CancelTurn();
        RefreshButton();
    }

    private void CancelTurn()
    {
        Coroutine running = turn;
        turn = null;
        if (running != null)
            StopCoroutine(running);

        walking = false;
        CloseTable();
    }

    private void CloseTable()
    {
        DiceTablePresentation closing = table;
        table = null;
        closing?.Dispose();
    }

    private void RefreshButton()
    {
        CloudRouteMap route = saves.RouteMap;
        rollButton.interactable = route != null && route.CanAdvance;
        buttonLabel.text = route != null && route.IsAtEnd ? "已到终点" : "投骰子";
        if (saveMenuButton != null)
            saveMenuButton.interactable = turn == null;
    }
}
