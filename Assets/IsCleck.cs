using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using DG.Tweening;
using UnityEngine.UI;


public class IsCleck : MonoBehaviour
{
    public CanvasGroup image;
    public CanvasGroup image2;
    public CanvasGroup image3;
    public CanvasGroup image4;
    [SerializeField] private GameObject dicePanel;
    [SerializeField] private GameObject saveEntry;

    public bool gameBecomeing;
    void Start()
    {
        gameBecomeing = false;
    }
    public void OnButtonClick()
    {
        if (gameBecomeing)
            return;

        gameBecomeing = true;
        Camera mainCamera = Camera.main;
        if (mainCamera != null && mainCamera.TryGetComponent(out CameraFollow follow))
            follow.Clicked();
        image.interactable = false;
        image2.interactable = false;
        image.blocksRaycasts = false;
        image2.blocksRaycasts = false;
        image4.blocksRaycasts = false;
        image4.interactable = false;
        Debug.Log("开始游戏");
        image.DOFade(0f, 0.5f);
        image2.DOFade(0f, 0.4f);
        image3.DOFade(0f, 0.4f);
        image4.DOFade(0f, 0.4f);
        image3.blocksRaycasts = false;
        image3.interactable = false;
        if (dicePanel != null)
            dicePanel.SetActive(true);
        if (saveEntry != null)
            saveEntry.SetActive(true);

    }

}
