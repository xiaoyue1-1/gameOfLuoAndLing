using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;
using Random = System.Random;

internal sealed class DiceTablePresentation : IDisposable
{
    private const float FieldOfView = 35f;
    private const float PhysicsStep = 1f / 120f;
    private const float MinimumAlignment = 0.985f;
    private const float SettleTime = 0.3f;
    private const float MaxThrowTime = 7f;
    private const float BaseHalfDepth = 4.15f;
    private const float MinimumTableAspect = 0.78f;
    private static readonly int[] GuidedSeeds = { 4, 0, 30, 14, 11, 3, 7, 1, 2, 25, 5, 192 };
    private static readonly Vector3 TableCenter = new Vector3(0f, 192f, 2048f);
    private static readonly int ShadowA = Shader.PropertyToID("_ShadowA");
    private static readonly int ShadowB = Shader.PropertyToID("_ShadowB");

    private readonly List<Object> ownedAssets = new List<Object>();
    private readonly Rigidbody[] dice = new Rigidbody[2];
    private Scene scene;
    private PhysicsScene simulation;
    private GameObject world;
    private GameObject overlay;
    private CanvasGroup overlayGroup;
    private Camera tableCamera;
    private RenderTexture cameraFrame;
    private Texture2D screenshot;
    private RawImage tableImage;
    private Text resultLabel;
    private Material tableSurface;
    private float halfWidth;
    private float halfDepth;
    private float throwHeight;

    private enum ThrowStatus { Rolling, Settled, Failed }

    private struct ThrowState
    {
        public float Simulated;
        public float Stable;
        public float Asleep;
        public int First;
        public int Second;
        public int Total => First + Second;
    }

    private readonly struct ThrowFrame
    {
        public readonly Pose First;
        public readonly Pose Second;

        public ThrowFrame(Rigidbody first, Rigidbody second)
        {
            First = new Pose(first.position, first.rotation);
            Second = second != null ? new Pose(second.position, second.rotation) : default;
        }
    }

    public int Steps { get; private set; }

    public bool Open(Texture2D capturedFrame, Font font, bool guided)
    {
        screenshot = Own(capturedFrame);
        Shader shader = Resources.Load<Shader>("DiceTableSurface");
        if (shader == null || !shader.isSupported)
            return false;

        float aspect = (float)screenshot.width / screenshot.height;
        float visibleHalfDepth = GetVisibleHalfDepth(aspect);
        float overheadDistance = visibleHalfDepth / Mathf.Tan(FieldOfView * 0.5f * Mathf.Deg2Rad);
        BuildPhysics(aspect, guided, shader);

        screenshot.wrapMode = TextureWrapMode.Clamp;
        screenshot.filterMode = FilterMode.Bilinear;
        cameraFrame = Own(new RenderTexture(screenshot.width, screenshot.height, 24, RenderTextureFormat.ARGB32)
        {
            name = "Dice Table Camera Frame",
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear
        });
        if (!cameraFrame.Create())
            return false;

        tableCamera = CreateRoot("Dice Table Perspective Camera", typeof(Camera)).GetComponent<Camera>();
        tableCamera.transform.SetParent(world.transform, false);
        tableCamera.clearFlags = CameraClearFlags.SolidColor;
        tableCamera.backgroundColor = new Color32(28, 36, 56, 255);
        tableCamera.orthographic = false;
        tableCamera.fieldOfView = FieldOfView;
        tableCamera.aspect = aspect;
        tableCamera.nearClipPlane = 0.03f;
        tableCamera.farClipPlane = overheadDistance * 2f + 10f;
        tableCamera.allowHDR = false;
        tableCamera.allowMSAA = false;
        tableCamera.useOcclusionCulling = false;
        tableCamera.targetTexture = cameraFrame;
        tableCamera.transform.SetLocalPositionAndRotation(Vector3.up * overheadDistance,
            Quaternion.LookRotation(Vector3.down, Vector3.forward));

        BuildTableSurface(shader, visibleHalfDepth * aspect, visibleHalfDepth);
        BuildOverlay(font);
        return true;
    }

    private static float GetVisibleHalfDepth(float aspect)
    {
        return BaseHalfDepth * Mathf.Max(1f, MinimumTableAspect / aspect);
    }

    private void BuildPhysics(float aspect, bool guided, Shader shader)
    {
        scene = SceneManager.CreateScene("Dice Table", new CreateSceneParameters(LocalPhysicsMode.Physics3D));
        simulation = scene.GetPhysicsScene();
        world = CreateRoot("Dice Table Stage");
        world.transform.position = TableCenter;
        halfDepth = guided ? BaseHalfDepth : GetVisibleHalfDepth(aspect);
        halfWidth = halfDepth * (guided ? MinimumTableAspect : aspect);
        throwHeight = halfDepth * 1.62f;
        BuildTrayColliders();
        BuildDice(shader);
    }

    public void Show()
    {
        tableImage.texture = cameraFrame;
        overlay.SetActive(true);
    }

    public IEnumerator BlendToMap()
    {
        const float duration = 0.23f;
        for (float elapsed = 0f; elapsed < duration; elapsed += Time.unscaledDeltaTime)
        {
            overlayGroup.alpha = Mathf.SmoothStep(1f, 0f, elapsed / duration);
            yield return null;
        }
    }

    public IEnumerator ThrowDice(Random random)
    {
        for (int attempt = 0; attempt < 2; attempt++)
        {
            LaunchRandom(random, dice.Length);
            float accumulator = 0f;
            var state = new ThrowState();
            ThrowStatus status = ThrowStatus.Rolling;
            while (status == ThrowStatus.Rolling)
            {
                accumulator += Mathf.Min(Time.unscaledDeltaTime, 0.067f);
                while (accumulator >= PhysicsStep && status == ThrowStatus.Rolling)
                {
                    accumulator -= PhysicsStep;
                    status = StepThrow(ref state, dice.Length);
                    if (status == ThrowStatus.Settled)
                    {
                        HoldDice(dice.Length);
                        ShowResult(state);
                        UpdateShadows(dice.Length);
                        yield break;
                    }
                }

                UpdateShadows(dice.Length);
                yield return null;
            }
        }

        ShowMessage("骰子未平放，请重投");
    }

    public IEnumerator ThrowGuidedDice(int total)
    {
        int count = total == 1 ? 1 : dice.Length;
        var frames = new List<ThrowFrame>(Mathf.CeilToInt(MaxThrowTime / PhysicsStep) + 1);
        LaunchRandom(new Random(GuidedSeeds[total - 1]), count);
        if (!RecordThrow(frames, count, out ThrowState state) || state.Total != total)
        {
            frames.Clear();
            LaunchSafely(total, count);
            if (!RecordThrow(frames, count, out state) || state.Total != total)
            {
                ResetDice();
                Debug.LogError($"Dice Table could not settle on checkpoint total {total}.");
                ShowMessage("骰子未平放，请重投");
                yield break;
            }
        }

        HoldDice(count);
        float frameIndex = 0f;
        while (frameIndex < frames.Count - 1)
        {
            int index = (int)frameIndex;
            PresentFrame(frames[index], frames[index + 1], frameIndex - index, count);
            yield return null;
            frameIndex += Mathf.Min(Time.unscaledDeltaTime, 0.067f) / PhysicsStep;
        }
        ThrowFrame last = frames[frames.Count - 1];
        PresentFrame(last, last, 0f, count);
        ShowResult(state);
    }

    private bool RecordThrow(List<ThrowFrame> frames, int count, out ThrowState state)
    {
        state = default;
        ThrowStatus status;
        frames.Add(new ThrowFrame(dice[0], count > 1 ? dice[1] : null));
        do
        {
            status = StepThrow(ref state, count);
            frames.Add(new ThrowFrame(dice[0], count > 1 ? dice[1] : null));
        }
        while (status == ThrowStatus.Rolling);
        return status == ThrowStatus.Settled;
    }

    private ThrowStatus StepThrow(ref ThrowState state, int count)
    {
        state.Simulated += PhysicsStep;
        simulation.Simulate(PhysicsStep);
        state.First = ReadStableFace(dice[0]);
        state.Second = count > 1 ? ReadStableFace(dice[1]) : 0;
        bool together = state.First > 0 && (count == 1 || state.Second > 0);
        state.Stable = together ? state.Stable + PhysicsStep : 0f;
        if (state.Stable >= SettleTime)
            return ThrowStatus.Settled;

        if (state.Simulated > 3.2f)
        {
            for (int index = 0; index < count; index++)
            {
                dice[index].drag = 0.65f;
                dice[index].angularDrag = 0.8f;
            }
        }

        bool asleep = dice[0].IsSleeping() && (count == 1 || dice[1].IsSleeping());
        state.Asleep = !together && asleep ? state.Asleep + PhysicsStep : 0f;
        return state.Simulated >= MaxThrowTime || state.Asleep > SettleTime
            ? ThrowStatus.Failed : ThrowStatus.Rolling;
    }

    private void HoldDice(int count)
    {
        for (int index = 0; index < count; index++)
        {
            dice[index].collisionDetectionMode = CollisionDetectionMode.Discrete;
            dice[index].isKinematic = true;
        }
    }

    private void PresentFrame(ThrowFrame from, ThrowFrame to, float blend, int count)
    {
        ApplyPose(dice[0].transform, from.First, to.First, blend);
        if (count > 1)
            ApplyPose(dice[1].transform, from.Second, to.Second, blend);
        UpdateShadows(count);
    }

    private static void ApplyPose(Transform die, Pose from, Pose to, float blend)
    {
        die.SetPositionAndRotation(Vector3.Lerp(from.position, to.position, blend),
            Quaternion.Slerp(from.rotation, to.rotation, blend));
    }

    private void ShowResult(ThrowState state)
    {
        Steps = state.Total;
        ShowMessage(state.Second > 0 ? $"{state.First}  +  {state.Second}  =  {Steps}" : $"{Steps} 点");
    }

    private void ShowMessage(string message)
    {
        resultLabel.text = message;
        resultLabel.transform.parent.gameObject.SetActive(true);
    }

    public void Dispose()
    {
        if (overlay != null)
            overlay.SetActive(false);
        if (world != null)
            world.SetActive(false);
        if (tableCamera != null)
            tableCamera.targetTexture = null;
        if (scene.IsValid() && scene.isLoaded)
            SceneManager.UnloadSceneAsync(scene);
        scene = default;
        if (cameraFrame != null)
            cameraFrame.Release();
        foreach (Object asset in ownedAssets)
            Object.Destroy(asset);
        ownedAssets.Clear();
    }

    private void BuildTableSurface(Shader shader, float visibleHalfWidth, float visibleHalfDepth)
    {
        tableSurface = MakeMaterial(shader, Color.white, 0f);
        tableSurface.mainTexture = screenshot;
        GameObject table = CreateRoot("Screenshot Tabletop", typeof(MeshFilter), typeof(MeshRenderer));
        table.transform.SetParent(world.transform, false);
        var mesh = Own(new Mesh { name = "Screen-Matched Tabletop" });
        mesh.vertices = new[]
        {
            new Vector3(-visibleHalfWidth, 0f, -visibleHalfDepth), new Vector3(-visibleHalfWidth, 0f, visibleHalfDepth),
            new Vector3(visibleHalfWidth, 0f, visibleHalfDepth), new Vector3(visibleHalfWidth, 0f, -visibleHalfDepth)
        };
        mesh.uv = new[] { Vector2.zero, Vector2.up, Vector2.one, Vector2.right };
        mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
        mesh.RecalculateNormals();
        table.GetComponent<MeshFilter>().sharedMesh = mesh;
        table.GetComponent<MeshRenderer>().sharedMaterial = tableSurface;
    }

    private void BuildTrayColliders()
    {
        const float wallThickness = 0.65f;
        float wallHeight = throwHeight + 2.4f;
        float width = halfWidth * 2f;
        float depth = halfDepth * 2f;
        var floorPhysics = Own(new PhysicMaterial("Table Cushion")
        {
            staticFriction = 0.67f, dynamicFriction = 0.53f,
            bounciness = 0.41f, bounceCombine = PhysicMaterialCombine.Maximum
        });
        var wallPhysics = Own(new PhysicMaterial("Tray Barrier")
        {
            staticFriction = 0.22f, dynamicFriction = 0.18f,
            bounciness = 0.23f, bounceCombine = PhysicMaterialCombine.Maximum
        });
        AddCollider("Table Surface", new Vector3(0f, -0.5f, 0f),
            new Vector3(width + 2f * wallThickness, 1f, depth + 2f * wallThickness), floorPhysics);

        foreach (float side in new[] { -1f, 1f })
        {
            AddCollider("Side Barrier", new Vector3(side * (halfWidth + wallThickness * 0.5f), wallHeight * 0.5f, 0f),
                new Vector3(wallThickness, wallHeight, depth + 2f * wallThickness), wallPhysics);
            AddCollider("End Barrier", new Vector3(0f, wallHeight * 0.5f, side * (halfDepth + wallThickness * 0.5f)),
                new Vector3(width + 2f * wallThickness, wallHeight, wallThickness), wallPhysics);
        }

        AddCollider("Overhead Safety Barrier", new Vector3(0f, wallHeight + 0.3f, 0f),
            new Vector3(width + 2f * wallThickness, 0.6f, depth + 2f * wallThickness), wallPhysics);
    }

    private void BuildDice(Shader shader)
    {
        Mesh mesh = shader != null ? Own(TabletopDieModel.Create()) : null;
        Material material = shader != null ? MakeMaterial(shader, Color.white, 1f) : null;
        if (material != null)
            material.SetFloat("_UseVertexColor", 1f);
        var contact = Own(new PhysicMaterial("Ivory Die Contact")
        {
            staticFriction = 0.56f, dynamicFriction = 0.48f,
            bounciness = 0.20f, bounceCombine = PhysicMaterialCombine.Maximum
        });

        for (int index = 0; index < dice.Length; index++)
        {
            GameObject die = CreateRoot($"Die {index + 1}", typeof(MeshFilter), typeof(MeshRenderer));
            die.SetActive(false);
            die.transform.SetParent(world.transform, false);
            die.GetComponent<MeshFilter>().sharedMesh = mesh;
            die.GetComponent<MeshRenderer>().sharedMaterial = material;
            BoxCollider box = die.AddComponent<BoxCollider>();
            box.size = Vector3.one * TabletopDieModel.Size;
            box.sharedMaterial = contact;
            Rigidbody body = die.AddComponent<Rigidbody>();
            body.mass = 0.26f;
            body.maxAngularVelocity = 25f;
            body.solverIterations = 12;
            body.solverVelocityIterations = 6;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            dice[index] = body;
        }
    }

    private void ResetDice()
    {
        foreach (Rigidbody die in dice)
            die.gameObject.SetActive(false);
    }

    private void LaunchRandom(Random random, int count)
    {
        ResetDice();
        Launch(dice[0], -1f, random);
        if (count > 1)
            Launch(dice[1], 1f, random);
    }

    private void Launch(Rigidbody die, float side, Random random)
    {
        float positionX = side * Mathf.Min(halfWidth * 0.47f, 2.9f) + NextRange(random, -0.2f, 0.2f);
        float positionZ = halfDepth * 0.63f + NextRange(random, -0.25f, 0.25f);
        Quaternion rotation = NextRotation(random);
        Vector3 direction = new Vector3(-side * NextRange(random, -0.15f, 0.63f), 0f, -1f).normalized;
        Vector3 velocity = direction * NextRange(random, 2.9f, 4.8f) + Vector3.down * NextRange(random, 1.4f, 2.5f);
        Vector3 spin = NextUnitVector(random) * NextRange(random, 8f, 15f);
        PrepareLaunch(die, new Vector3(positionX, throwHeight, positionZ), rotation, velocity, spin,
            RigidbodyConstraints.None);
    }

    private void LaunchSafely(int total, int count)
    {
        ResetDice();
        int first = (total + 1) / 2;
        LaunchSafely(dice[0], -1f, first);
        if (count > 1)
            LaunchSafely(dice[1], 1f, total - first);
    }

    private void LaunchSafely(Rigidbody die, float side, int face)
    {
        Quaternion rotation = Quaternion.AngleAxis(side * 23f, Vector3.up) * TabletopDieModel.FaceUp(face);
        PrepareLaunch(die, new Vector3(side * halfWidth * 0.44f, throwHeight * 0.67f, halfDepth * 0.42f),
            rotation, new Vector3(0f, -1.8f, -2.4f), Vector3.up * (side * 6f),
            RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ);
    }

    private static void PrepareLaunch(Rigidbody die, Vector3 position, Quaternion rotation, Vector3 velocity,
        Vector3 spin, RigidbodyConstraints constraints)
    {
        die.transform.SetLocalPositionAndRotation(position, rotation);
        die.isKinematic = false;
        die.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        die.constraints = constraints;
        die.drag = 0.13f;
        die.angularDrag = 0.19f;
        die.gameObject.SetActive(true);
        die.velocity = velocity;
        die.angularVelocity = spin;
    }

    private static float NextRange(Random random, float min, float max)
    {
        return Mathf.Lerp(min, max, (float)random.NextDouble());
    }

    private static Quaternion NextRotation(Random random)
    {
        float fraction = (float)random.NextDouble();
        float firstAngle = NextRange(random, 0f, 2f * Mathf.PI);
        float secondAngle = NextRange(random, 0f, 2f * Mathf.PI);
        float firstRadius = Mathf.Sqrt(1f - fraction);
        float secondRadius = Mathf.Sqrt(fraction);
        return new Quaternion(
            firstRadius * Mathf.Sin(firstAngle), firstRadius * Mathf.Cos(firstAngle),
            secondRadius * Mathf.Sin(secondAngle), secondRadius * Mathf.Cos(secondAngle));
    }

    private static Vector3 NextUnitVector(Random random)
    {
        float height = NextRange(random, -1f, 1f);
        float angle = NextRange(random, 0f, 2f * Mathf.PI);
        float radius = Mathf.Sqrt(1f - height * height);
        return new Vector3(radius * Mathf.Cos(angle), height, radius * Mathf.Sin(angle));
    }

    private int ReadStableFace(Rigidbody die)
    {
        Vector3 local = die.position - TableCenter;
        float restingY = TabletopDieModel.Size * 0.5f;
        if (local.y < restingY - 0.10f || local.y > restingY + 0.16f ||
            Mathf.Abs(local.x) >= halfWidth || Mathf.Abs(local.z) >= halfDepth ||
            die.velocity.sqrMagnitude > 0.08f * 0.08f || die.angularVelocity.sqrMagnitude > 0.18f * 0.18f)
            return 0;

        int face = TabletopDieModel.ReadUpwardFace(die.rotation, out float alignment);
        return alignment >= MinimumAlignment ? face : 0;
    }

    private void UpdateShadows(int count)
    {
        SetShadow(ShadowA, dice[0]);
        if (count > 1)
            SetShadow(ShadowB, dice[1]);
    }

    private void SetShadow(int property, Rigidbody die)
    {
        Vector3 position = die.transform.position;
        float height = Mathf.Max(0f, position.y - TableCenter.y - TabletopDieModel.Size * 0.5f);
        tableSurface.SetVector(property, new Vector4(position.x + 0.09f * height, position.z + 0.09f * height,
            0.88f + height * 0.19f, 0.55f / (1f + height * 1.8f)));
    }

    private void BuildOverlay(Font font)
    {
        overlay = CreateRoot("Dice Table View", typeof(RectTransform), typeof(Canvas),
            typeof(CanvasScaler), typeof(CanvasGroup), typeof(GraphicRaycaster));
        overlay.SetActive(false);
        overlayGroup = overlay.GetComponent<CanvasGroup>();
        Canvas canvas = overlay.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = short.MaxValue;
        CanvasScaler scaler = overlay.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Shrink;

        tableImage = AddFullImage("Perspective Frame", overlay.transform);
        tableImage.raycastTarget = true;

        var badge = new GameObject("Roll Result", typeof(RectTransform), typeof(Image));
        badge.transform.SetParent(overlay.transform, false);
        RectTransform rectangle = badge.GetComponent<RectTransform>();
        rectangle.anchorMin = rectangle.anchorMax = rectangle.pivot = new Vector2(0.5f, 1f);
        rectangle.sizeDelta = new Vector2(400f, 74f);
        rectangle.anchoredPosition = new Vector2(0f, -40f);
        Image backing = badge.GetComponent<Image>();
        backing.color = new Color32(35, 46, 68, 236);
        backing.raycastTarget = false;

        var label = new GameObject("Points", typeof(RectTransform), typeof(Text));
        label.transform.SetParent(badge.transform, false);
        resultLabel = label.GetComponent<Text>();
        Stretch(resultLabel.rectTransform);
        resultLabel.font = font;
        resultLabel.fontSize = 36;
        resultLabel.alignment = TextAnchor.MiddleCenter;
        resultLabel.color = new Color32(255, 244, 218, 255);
        resultLabel.raycastTarget = false;
        badge.SetActive(false);
    }

    private static RawImage AddFullImage(string name, Transform parent)
    {
        var image = new GameObject(name, typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
        image.transform.SetParent(parent, false);
        Stretch(image.rectTransform);
        return image;
    }

    private static void Stretch(RectTransform rectangle)
    {
        rectangle.anchorMin = Vector2.zero;
        rectangle.anchorMax = Vector2.one;
        rectangle.offsetMin = rectangle.offsetMax = Vector2.zero;
    }

    private GameObject CreateRoot(string name, params Type[] components)
    {
        var root = new GameObject(name, components);
        SceneManager.MoveGameObjectToScene(root, scene);
        return root;
    }

    private void AddCollider(string name, Vector3 position, Vector3 size, PhysicMaterial material)
    {
        GameObject container = CreateRoot(name);
        container.transform.SetParent(world.transform, false);
        container.transform.localPosition = position;
        BoxCollider box = container.AddComponent<BoxCollider>();
        box.size = size;
        box.sharedMaterial = material;
    }

    private Material MakeMaterial(Shader shader, Color tint, float shading)
    {
        Material material = Own(new Material(shader) { color = tint });
        material.SetFloat("_Shading", shading);
        return material;
    }

    private T Own<T>(T asset) where T : Object
    {
        ownedAssets.Add(asset);
        return asset;
    }
}
