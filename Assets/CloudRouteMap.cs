using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public sealed class CloudRouteMap : MonoBehaviour
{
    private const float StepDuration = 0.28f;
    private const int CheckpointNode = 50;
    private const int GuidedRollStart = CheckpointNode - 12;
    private const int MarkerFrameSize = 32;
    private const int MarkerSheetSide = 4;
    private const int MarkerFrameCount = MarkerSheetSide * MarkerSheetSide;
    private const float MarkerFramesPerSecond = 10f;
    private static readonly string[] MarkerSheets =
    {
        "amber", "aqua", "coral", "lavender", "battle_red", "exclamation_red"
    };

    private readonly struct AnimatedMarker
    {
        public readonly SpriteRenderer Renderer;
        public readonly Sprite[] Frames;
        public readonly int Phase;

        public AnimatedMarker(SpriteRenderer renderer, Sprite[] frames, int phase)
        {
            Renderer = renderer;
            Frames = frames;
            Phase = phase;
        }
    }

    private readonly Dictionary<string, Sprite> sprites = new Dictionary<string, Sprite>();
    private readonly List<Vector3> playerStops = new List<Vector3>();
    private readonly Sprite[][] markerFrames = new Sprite[MarkerSheets.Length][];
    private readonly List<AnimatedMarker> markers = new List<AnimatedMarker>();
    private SlAndSave saves;
    private CameraFollow cameraFollow;
    private Transform routeRoot;
    private Transform player;
    private GameBecome previousMovement;
    private SpriteRenderer playerRenderer;
    private Vector3 playerBaseScale;
    private float playerBaseHeight;
    private float playerBaseFootOffset;
    private Vector3 layoutOffset;
    private int currentNode;
    private int previousMarkerFrame = -1;

    public bool CanAdvance => player != null && currentNode < playerStops.Count - 1;
    public bool IsAtEnd => playerStops.Count > 0 && currentNode == playerStops.Count - 1;
    public int GuidedRollTotal => playerStops.Count > CheckpointNode &&
        currentNode >= GuidedRollStart && currentNode < CheckpointNode ? CheckpointNode - currentNode : 0;

    public void Initialize(SlAndSave saveManager, CameraFollow follow)
    {
        saves = saveManager;
        cameraFollow = follow;
        player = follow.target;
        if (player != null)
        {
            previousMovement = player.GetComponent<GameBecome>();
            playerRenderer = player.GetComponent<SpriteRenderer>();
            playerBaseScale = player.localScale;
            if (playerRenderer != null)
            {
                playerBaseHeight = playerRenderer.bounds.size.y;
                playerBaseFootOffset = player.position.y - playerRenderer.bounds.min.y;
            }
        }

        foreach (Sprite sprite in Resources.LoadAll<Sprite>("CloudPath"))
            sprites[sprite.name] = sprite;
        for (int index = 0; index < MarkerSheets.Length; index++)
            markerFrames[index] = LoadMarkerFrames(MarkerSheets[index]);

        saves.DataLoaded += Rebuild;
        saves.BeforeSave += CapturePlayer;
        Rebuild(saves.now);
    }

    private void Rebuild(SlAndSave.savedata data)
    {
        if (data == null || !data.hasMapSeed || !NoiseRouteGenerator.SupportsVersion(data.mapGeneratorVersion))
            return;

        if (!sprites.ContainsKey("start_cell") || !sprites.ContainsKey("cloud_cell_01")
            || !sprites.ContainsKey("connector_horizontal") || !sprites.ContainsKey("connector_vertical"))
        {
            Debug.LogError("Cloud route sprites are missing from Resources/CloudPath.", this);
            return;
        }

        List<Vector2Int> route = NoiseRouteGenerator.Generate(data.mapSeed, data.mapSettings, data.mapGeneratorVersion);
        if (routeRoot != null)
        {
            routeRoot.gameObject.SetActive(false);
            Destroy(routeRoot.gameObject);
        }
        markers.Clear();
        previousMarkerFrame = -1;

        routeRoot = new GameObject("Generated Cloud Route").transform;
        routeRoot.SetParent(transform, false);
        Bounds bounds = cameraFollow.mapBackground != null
            ? cameraFollow.mapBackground.bounds
            : new Bounds(Vector3.zero, new Vector3(30.72f, 10.24f, 0f));
        float spacing = Mathf.Min(data.mapSettings.nodeSpacing,
            bounds.size.x / (data.mapSettings.columns + 2f),
            bounds.size.y / (data.mapSettings.rows + 2f));
        float tileSize = spacing * 2f / 3f;
        Vector3 origin = new Vector3(
            bounds.center.x - (data.mapSettings.columns - 1) * spacing * 0.5f,
            bounds.center.y - (data.mapSettings.rows - 1) * spacing * 0.5f, 0f);
        float bottomClearance = Mathf.Max(0f,
            bounds.extents.y - (data.mapSettings.rows - 1) * spacing * 0.5f - spacing);
        layoutOffset = Vector3.down * Mathf.Min(bounds.size.y * 0.15f, bottomClearance);
        origin += layoutOffset;
        int sortingLayer = cameraFollow.mapBackground != null
            ? cameraFollow.mapBackground.sortingLayerID : 0;
        int sortingOrder = cameraFollow.mapBackground != null
            ? cameraFollow.mapBackground.sortingOrder + 1 : -10;

        for (int index = 1; index < route.Count; index++)
        {
            Vector3 previous = WorldPosition(route[index - 1], origin, spacing);
            Vector3 current = WorldPosition(route[index], origin, spacing);
            string connection = route[index].y == route[index - 1].y
                ? "connector_horizontal" : "connector_vertical";
            Draw(connection, (previous + current) * 0.5f, tileSize, sortingLayer, sortingOrder);
        }

        for (int index = 0; index < route.Count; index++)
        {
            Vector3 position = WorldPosition(route[index], origin, spacing);
            if (index > 0 && index < route.Count - 1)
            {
                Vector2Int incoming = route[index - 1] - route[index];
                Vector2Int outgoing = route[index + 1] - route[index];
                if (incoming.x != -outgoing.x || incoming.y != -outgoing.y)
                {
                    bool north = incoming.y > 0 || outgoing.y > 0;
                    bool east = incoming.x > 0 || outgoing.x > 0;
                    Draw("corner_" + (north ? "n" : "s") + (east ? "e" : "w"),
                        position, tileSize, sortingLayer, sortingOrder);
                }
            }

            string node = index == 0 ? "start_cell" : index == route.Count - 1 ? "end_w"
                : "cloud_cell_0" + (NoiseRouteGenerator.Variant(data.mapSeed, index) + 1);
            Draw(node, position, tileSize, sortingLayer, sortingOrder + 1);
            int markerIndex = NoiseRouteGenerator.GetMarkerIndex(data.mapSeed, index, MarkerSheets.Length);
            DrawMarker(markerIndex, NoiseRouteGenerator.MarkerVariation(data.mapSeed, index),
                position, tileSize, sortingLayer, sortingOrder + 3);
        }

        playerStops.Clear();
        currentNode = 0;
        if (player == null || route.Count == 0)
            return;

        if (previousMovement != null)
            previousMovement.StopMoving();

        float scale = playerBaseHeight > 0f ? tileSize * 1.25f / playerBaseHeight : 1f;
        player.localScale = playerBaseScale * scale;
        if (playerRenderer != null)
        {
            playerRenderer.sortingLayerID = sortingLayer;
            playerRenderer.sortingOrder = Mathf.Max(playerRenderer.sortingOrder, sortingOrder + 2);
        }

        Vector3 playerOffset = new Vector3(0f, playerBaseFootOffset * scale, player.position.z);
        foreach (Vector2Int node in route)
            playerStops.Add(WorldPosition(node, origin, spacing) + playerOffset);

        if (data.hasMapPlayerNode)
            currentNode = Mathf.Clamp(data.mapPlayerNode, 0, playerStops.Count - 1);
        else if (data.hasMapPlayerPosition)
            currentNode = FindClosestNode(data.mapPlayerPosition + layoutOffset);

        RestorePlayerToCurrentNode();
    }

    public IEnumerator WalkForward(int steps)
    {
        if (!CanAdvance || steps < 1)
            yield break;

        if (previousMovement != null)
            previousMovement.StopMoving();

        int destination = currentNode + Mathf.Min(steps, playerStops.Count - 1 - currentNode);
        while (currentNode < destination)
        {
            Vector3 start = player.position;
            Vector3 end = playerStops[currentNode + 1];
            for (float elapsed = 0f; elapsed < StepDuration; elapsed += Time.deltaTime)
            {
                player.position = Vector3.Lerp(start, end, elapsed / StepDuration);
                yield return null;
            }

            player.position = end;
            currentNode++;
            yield return null;
        }
    }

    public void RestorePlayerToCurrentNode()
    {
        if (player != null && playerStops.Count > 0)
            player.position = playerStops[currentNode];
    }

    private int FindClosestNode(Vector3 position)
    {
        int nearest = 0;
        float bestDistance = float.PositiveInfinity;
        for (int index = 0; index < playerStops.Count; index++)
        {
            float distance = (position - playerStops[index]).sqrMagnitude;
            if (distance < bestDistance)
            {
                nearest = index;
                bestDistance = distance;
            }
        }

        return nearest;
    }

    private void CapturePlayer(SlAndSave.savedata data)
    {
        if (player == null || playerStops.Count == 0 || data != saves.now)
            return;

        data.mapPlayerNode = currentNode;
        data.hasMapPlayerNode = true;
        data.mapPlayerPosition = playerStops[currentNode] - layoutOffset;
        data.hasMapPlayerPosition = true;
    }

    private void Draw(string spriteName, Vector3 position, float tileSize, int sortingLayer, int sortingOrder)
    {
        if (!sprites.TryGetValue(spriteName, out Sprite sprite))
            return;

        CreateRenderer(spriteName, sprite, position, tileSize, sortingLayer, sortingOrder);
    }

    private SpriteRenderer CreateRenderer(string spriteName, Sprite sprite, Vector3 position,
        float size, int sortingLayer, int sortingOrder)
    {
        var tile = new GameObject(spriteName, typeof(SpriteRenderer));
        tile.transform.SetParent(routeRoot, false);
        tile.transform.position = position;
        tile.transform.localScale = Vector3.one * (size / sprite.bounds.size.x);
        SpriteRenderer renderer = tile.GetComponent<SpriteRenderer>();
        renderer.sprite = sprite;
        renderer.sortingLayerID = sortingLayer;
        renderer.sortingOrder = sortingOrder;
        return renderer;
    }

    private void DrawMarker(int sheetIndex, uint variation, Vector3 position,
        float tileSize, int sortingLayer, int sortingOrder)
    {
        Sprite[] frames = markerFrames[sheetIndex];
        if (frames == null)
            return;

        int phase = (int)((variation >> 8) % MarkerFrameCount);
        SpriteRenderer renderer = CreateRenderer("Marker " + MarkerSheets[sheetIndex], frames[phase],
            position + Vector3.up * (tileSize * 0.72f), tileSize * 0.85f, sortingLayer, sortingOrder);
        markers.Add(new AnimatedMarker(renderer, frames, phase));
    }

    private Sprite[] LoadMarkerFrames(string sheetName)
    {
        const int sheetSize = MarkerFrameSize * MarkerSheetSide;
        Texture2D texture = Resources.Load<Texture2D>("CloudRouteMarkers/" + sheetName + "_sheet");
        if (texture == null || texture.width != sheetSize || texture.height != sheetSize)
        {
            Debug.LogWarning("Missing or invalid cloud route marker sheet: " + sheetName, this);
            return null;
        }

        var frames = new Sprite[MarkerFrameCount];
        for (int index = 0; index < frames.Length; index++)
        {
            int column = index % MarkerSheetSide;
            int row = MarkerSheetSide - 1 - index / MarkerSheetSide;
            var rect = new Rect(column * MarkerFrameSize, row * MarkerFrameSize, MarkerFrameSize, MarkerFrameSize);
            frames[index] = Sprite.Create(texture, rect, Vector2.one * 0.5f, MarkerFrameSize, 0, SpriteMeshType.FullRect);
        }
        return frames;
    }

    private void Update()
    {
        if (markers.Count == 0)
            return;

        int frame = Mathf.FloorToInt(Time.time * MarkerFramesPerSecond) % MarkerFrameCount;
        if (frame == previousMarkerFrame)
            return;

        previousMarkerFrame = frame;
        foreach (AnimatedMarker marker in markers)
            marker.Renderer.sprite = marker.Frames[(frame + marker.Phase) % MarkerFrameCount];
    }

    private static Vector3 WorldPosition(Vector2Int cell, Vector3 origin, float spacing)
    {
        return origin + new Vector3(cell.x * spacing, cell.y * spacing, 0f);
    }

    private void OnDestroy()
    {
        if (saves != null)
        {
            saves.DataLoaded -= Rebuild;
            saves.BeforeSave -= CapturePlayer;
        }

        foreach (Sprite[] frames in markerFrames)
        {
            if (frames == null)
                continue;
            foreach (Sprite frame in frames)
                Destroy(frame);
        }
    }
}
