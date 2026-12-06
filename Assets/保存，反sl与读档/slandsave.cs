using System;
using UnityEngine;
using System.IO;


public class SlAndSave : MonoBehaviour
{
    private const int RandomTableLength = 1000;
    private const int MaxDieFace = 6;
    private const int DiceSeedDigits = 11;
    public const int SlotCount = 12;

    public savedata now = null;
    public int lingPlace;
    public int ActiveSlot { get; private set; }

    public event System.Action<savedata> DataLoaded;
    public event System.Action<savedata> BeforeSave;
    private CloudRouteMap routeMap;

    public CloudRouteMap RouteMap => routeMap;

    public enum SlotState { Empty, Ready, Invalid, Unavailable }

    public readonly struct SlotInfo
    {
        public readonly SlotState State;
        public readonly DateTime LastWriteUtc;
        public readonly string Name;
        public readonly int RouteStep;
        public readonly int RouteLength;
        internal readonly string PreviewId;

        internal SlotInfo(SlotState state, DateTime lastWriteUtc = default, savedata data = null)
        {
            State = state;
            LastWriteUtc = data != null && data.savedAtUtcTicks > 0 && data.savedAtUtcTicks <= DateTime.MaxValue.Ticks
                ? new DateTime(data.savedAtUtcTicks, DateTimeKind.Utc) : lastWriteUtc;
            Name = data?.name;
            PreviewId = data?.previewId;
            RouteStep = -1;
            RouteLength = 0;
            if (data == null || !data.hasMapPlayerNode)
                return;

            RouteLength = data.mapGeneratorVersion == 1
                ? NoiseRouteGenerator.Generate(data.mapSeed, data.mapSettings, 1).Count - 1
                : data.mapSettings.steps;
            RouteStep = Mathf.Clamp(data.mapPlayerNode, 0, RouteLength);
        }
    }

    private void Awake()
    {
        if (now == null)
            now = new savedata();
        EnsureMapData(now);
        Become();
    }

    private void Start()
    {
        Camera mainCamera = Camera.main;
        CameraFollow follow = mainCamera != null ? mainCamera.GetComponent<CameraFollow>() : null;
        if (follow == null)
        {
            Debug.LogWarning("Cloud route needs a main camera with CameraFollow.", this);
            return;
        }

        routeMap = new GameObject("Cloud Route Map").AddComponent<CloudRouteMap>();
        routeMap.Initialize(this, follow);
    }

    private void OnDestroy()
    {
        if (routeMap != null)
            Destroy(routeMap.gameObject);
    }

    private static void EnsureMapData(savedata data, string legacyJson = null)
    {
        if (data == null)
            throw new System.ArgumentNullException(nameof(data));
        if (data.hasMapSeed && data.mapGeneratorVersion != 0
            && !NoiseRouteGenerator.SupportsVersion(data.mapGeneratorVersion))
            throw new System.InvalidOperationException("Unsupported map generator version.");

        if (!data.hasMapSeed)
        {
            if (legacyJson == null)
                data.mapSeed = System.Guid.NewGuid().GetHashCode();
            else
            {
                unchecked
                {
                    uint hash = 2166136261;
                    foreach (char character in legacyJson)
                        hash = (hash ^ character) * 16777619;
                    data.mapSeed = (int)hash;
                }
            }
            data.hasMapSeed = true;
        }

        if (data.mapGeneratorVersion == 0)
            data.mapGeneratorVersion = NoiseRouteGenerator.Version;
        if (data.mapSettings == null)
            data.mapSettings = new NoiseRouteSettings();
        data.mapSettings.Normalize(data.mapGeneratorVersion);
    }

    public int getNumber()
    {
        now.nowIndex = now.nowIndex >= -1 && now.nowIndex < now.index.Length - 1
            ? now.nowIndex + 1 : 0;
        return now.index[now.nowIndex];
    }

    internal System.Random CreateDiceRandom()
    {
        int seed = 0;
        for (int digit = 0; digit < DiceSeedDigits; digit++)
            seed = seed * MaxDieFace + (getNumber() - 1);
        return new System.Random(seed);
    }

    public int[] Become()
    {
        EnsureRandomTable(now);
        return now.index;
    }

    private void EnsureRandomTable(savedata data)
    {
        if (data.index != null && data.index.Length > 0 &&
            System.Array.TrueForAll(data.index, number => number >= 1 && number <= MaxDieFace))
            return;

        var random = new System.Random(data.mapSeed);
        var numbers = new int[RandomTableLength];
        for (int entry = 0; entry < numbers.Length; entry++)
            numbers[entry] = random.Next(1, MaxDieFace + 1);

        int remaining = lingPlace;
        for (int entry = 0; entry < numbers.Length && remaining > 0; entry++)
        {
            if (remaining <= MaxDieFace)
            {
                numbers[entry] = remaining;
                break;
            }
            remaining -= numbers[entry];
        }

        data.index = numbers;
        data.nowIndex = -1;
    }


    [System.Serializable]
    public class savedata
    {
        public string name;
        public int[] index = new int[RandomTableLength];
        public int nowIndex;
        public int hp;
        public int sp;
        public int nowPlace;
        public bool hasMapSeed;
        public int mapSeed;
        public int mapGeneratorVersion;
        public NoiseRouteSettings mapSettings;
        public bool hasMapPlayerPosition;
        public Vector3 mapPlayerPosition;
        public bool hasMapPlayerNode;
        public int mapPlayerNode;
        public long savedAtUtcTicks;
        public string previewId;
    }
    public SlotInfo ReadSlot(int slot)
    {
        return ReadSlot(slot, out _);
    }

    public bool TrySaveSlot(int slot, bool allowOverwrite, byte[] previewJpeg)
    {
        if (now == null || previewJpeg == null || previewJpeg.Length == 0)
            return false;

        string path = SlotPath(slot);
        string previewId = Guid.NewGuid().ToString("N");
        string pendingPath = path + "." + previewId + ".tmp";
        string previewPath = PreviewPath(slot, previewId);
        long previousTime = now.savedAtUtcTicks;
        string previousPreview = now.previewId;
        string replacedPreview = allowOverwrite ? ReadSlot(slot).PreviewId : null;
        bool saved = false;
        try
        {
            EnsureMapData(now);
            EnsureRandomTable(now);
            BeforeSave?.Invoke(now);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            now.savedAtUtcTicks = DateTime.UtcNow.Ticks;
            now.previewId = previewId;
            File.WriteAllBytes(previewPath, previewJpeg);
            File.WriteAllText(pendingPath, JsonUtility.ToJson(now, true));
            if (allowOverwrite && File.Exists(path))
                File.Replace(pendingPath, path, null);
            else
                File.Move(pendingPath, path);
            saved = true;
            ActiveSlot = slot;
            if (Guid.TryParseExact(replacedPreview, "N", out Guid replacedId))
                RemoveOptionalFile(PreviewPath(slot, replacedId.ToString("N")));
            return true;
        }
        catch (Exception exception)
        {
            Debug.LogWarning("存档失败: " + exception.Message, this);
            return false;
        }
        finally
        {
            RemoveOptionalFile(pendingPath);
            if (!saved)
            {
                now.savedAtUtcTicks = previousTime;
                now.previewId = previousPreview;
                RemoveOptionalFile(previewPath);
            }
        }
    }

    public bool TryLoadSlot(int slot)
    {
        if (ReadSlot(slot, out savedata data).State != SlotState.Ready)
            return false;

        EnsureRandomTable(data);
        now = data;
        ActiveSlot = slot;
        DataLoaded?.Invoke(data);
        return true;
    }

    public bool TryDeleteSlot(int slot)
    {
        string path = SlotPath(slot);
        try
        {
            if (Directory.Exists(Path.GetDirectoryName(path)))
                File.Delete(path);
            if (ActiveSlot == slot)
                ActiveSlot = 0;
            RemoveSlotPreviews(slot);
            return true;
        }
        catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
        {
            Debug.LogWarning("删除存档失败: " + exception.Message, this);
            return false;
        }
    }

    public byte[] ReadPreview(int slot, SlotInfo info)
    {
        if (!Guid.TryParseExact(info.PreviewId, "N", out Guid id))
            return null;

        try
        {
            string path = PreviewPath(slot, id.ToString("N"));
            var file = new FileInfo(path);
            return file.Exists && file.Length <= 1024 * 1024 ? File.ReadAllBytes(path) : null;
        }
        catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
        {
            return null;
        }
    }

    private void RemoveSlotPreviews(int slot)
    {
        string directory = Path.GetDirectoryName(SlotPath(slot));
        try
        {
            if (!Directory.Exists(directory))
                return;

            foreach (string path in Directory.EnumerateFiles(directory, "preview-*.jpg"))
            {
                string name = Path.GetFileNameWithoutExtension(path);
                if (Guid.TryParseExact(name.Substring("preview-".Length), "N", out _))
                    RemoveOptionalFile(path);
            }
        }
        catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
        {
            Debug.LogWarning("存档截图清理失败: " + exception.Message, this);
        }
    }

    private void RemoveOptionalFile(string path)
    {
        try
        {
            if (File.Exists(path))
                File.Delete(path);
        }
        catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
        {
            Debug.LogWarning("存档文件清理失败: " + exception.Message, this);
        }
    }

    private SlotInfo ReadSlot(int slot, out savedata data)
    {
        data = null;
        string path = SlotPath(slot);
        DateTime lastWrite = default;
        try
        {
            string json = File.ReadAllText(path);
            lastWrite = File.GetLastWriteTimeUtc(path);
            var candidate = new savedata { nowIndex = int.MinValue, index = null };
            JsonUtility.FromJsonOverwrite(json, candidate);
            if (candidate.nowIndex == int.MinValue)
                return new SlotInfo(SlotState.Invalid, lastWrite);
            EnsureMapData(candidate, json);
            var info = new SlotInfo(SlotState.Ready, lastWrite, candidate);
            data = candidate;
            return info;
        }
        catch (Exception exception) when (exception is FileNotFoundException || exception is DirectoryNotFoundException)
        {
            return new SlotInfo(SlotState.Empty);
        }
        catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
        {
            return new SlotInfo(SlotState.Unavailable);
        }
        catch (Exception exception) when (exception is ArgumentException || exception is InvalidOperationException)
        {
            return new SlotInfo(SlotState.Invalid, lastWrite);
        }
    }

    private static string SlotPath(int slot)
    {
        if (slot < 1 || slot > SlotCount)
            throw new ArgumentOutOfRangeException(nameof(slot));
        return Path.Combine(Application.persistentDataPath, "Save" + slot, "gameData.json");
    }

    private static string PreviewPath(int slot, string id)
    {
        return Path.Combine(Path.GetDirectoryName(SlotPath(slot)), "preview-" + id + ".jpg");
    }
}
