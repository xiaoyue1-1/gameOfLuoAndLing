using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

[DisallowMultipleComponent]
[RequireComponent(typeof(Image))]
public sealed class DiceAnimationPlayer : MonoBehaviour
{
    [SerializeField] private Sprite[] frames = new Sprite[0];
    [SerializeField, Min(0.01f)] private float framesPerSecond = 12.5f;
    [SerializeField] private bool useUnscaledTime = true;
    [SerializeField] private UnityEvent onCompleted = new UnityEvent();

    private Image targetImage;
    private double elapsed;
    private bool playing;
    private bool paused;
    private bool looping;
    private int currentFrame;
    private Sprite finalFace;

    public bool IsPlaying => playing && !paused;
    public bool IsPaused => playing && paused;
    public int CurrentFrame => currentFrame;
    public int FrameCount => frames == null ? 0 : frames.Length;
    public float ClipDuration => FrameCount / Mathf.Max(0.01f, framesPerSecond);
    public UnityEvent Completed => onCompleted;

    private void Awake()
    {
        targetImage = GetComponent<Image>();
        ShowFrame(0);
    }

    private void Update()
    {
        if (!playing || paused)
            return;

        elapsed += useUnscaledTime ? Time.unscaledDeltaTime : Time.deltaTime;
        double duration = ClipDuration;

        if (!looping && elapsed >= duration)
        {
            playing = false;
            ShowFrame(FrameCount - 1);
            if (finalFace != null)
            {
                targetImage.sprite = finalFace;
                finalFace = null;
            }
            onCompleted.Invoke();
            return;
        }

        if (looping)
            elapsed %= duration;

        int frameIndex = Mathf.Min((int)(elapsed * framesPerSecond), FrameCount - 1);
        if (frameIndex != currentFrame)
            ShowFrame(frameIndex);
    }

    private void OnDisable()
    {
        Stop();
    }

    private void OnValidate()
    {
        if (float.IsNaN(framesPerSecond) || float.IsInfinity(framesPerSecond))
            framesPerSecond = 12.5f;

        framesPerSecond = Mathf.Max(0.01f, framesPerSecond);
    }

    public void Play()
    {
        BeginPlayback(false);
    }

    public bool PlayToFace(Sprite face)
    {
        return face != null && BeginPlayback(false, face);
    }

    public void PlayLoop()
    {
        BeginPlayback(true);
    }

    public void Pause()
    {
        if (playing)
            paused = true;
    }

    public void Resume()
    {
        paused = false;
    }

    public void Stop()
    {
        playing = false;
        paused = false;
        looping = false;
        elapsed = 0d;
        finalFace = null;
        ShowFrame(0);
    }

    private bool BeginPlayback(bool loop, Sprite face = null)
    {
        if (!isActiveAndEnabled)
            return false;

        if (FrameCount == 0 || framesPerSecond <= 0f ||
            float.IsNaN(framesPerSecond) || float.IsInfinity(framesPerSecond))
        {
            Debug.LogWarning("骰子动画缺少帧或播放帧率无效。", this);
            return false;
        }

        for (int frameIndex = 0; frameIndex < FrameCount; frameIndex++)
        {
            if (frames[frameIndex] == null)
            {
                Debug.LogWarning("骰子动画包含未分配的帧。", this);
                return false;
            }
        }

        elapsed = 0d;
        finalFace = face;
        looping = loop;
        paused = false;
        playing = true;
        ShowFrame(0);
        return true;
    }

    private void ShowFrame(int frameIndex)
    {
        if (frameIndex < 0 || frameIndex >= FrameCount || frames[frameIndex] == null)
            return;

        if (targetImage == null)
            targetImage = GetComponent<Image>();

        currentFrame = frameIndex;
        targetImage.sprite = frames[frameIndex];
    }
}
