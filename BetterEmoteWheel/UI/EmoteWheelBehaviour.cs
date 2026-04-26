using BetterEmoteWheel.Runtime;
using UnityEngine;

namespace BetterEmoteWheel.UI;

internal sealed class EmoteWheelBehaviour : MonoBehaviour
{
    private static readonly Vector2Int[] GridSlotOrder =
    {
        new(0, 0), new(1, 0), new(2, 0),
        new(0, 1),             new(2, 1),
        new(0, 2), new(1, 2), new(2, 2)
    };

    private const int GridPageSize = 8;
    private const int HorizontalVisibleCount = 6;
    private const int VerticalVisibleCount = 6;
    private const float CircleRadius = 210f;
    private const float CardWidth = 92f;
    private const float CardHeight = 104f;
    private const float IconSize = 48f;
    private const float CardGap = 12f;
    private const float CancelSize = 76f;
    private const float VirtualMouseSensitivity = 22f;
    private const float VirtualMouseDotSize = 10f;
    private const float DirectionSelectDeadZone = 52f;
    private const float DirectionSelectMaxDistance = 340f;

    private int _selectedIndex;
    private float _selectedIndexRaw;
    private bool _wasOpen;
    private bool _playedThisOpen;
    private bool _virtualMouseReady;
    private bool _cancelHovered;
    private bool _removeModeWasActive;
    private int _removeTargetIndex = -1;
    private int _directionalTargetIndex = -1;
    private float _directionalTargetScore = float.MaxValue;
    private Vector2 _virtualMousePosition;

    private Texture2D? _lineTexture;
    private GUIStyle? _centerLabelStyle;
    private GUIStyle? _smallLabelStyle;
    private GUIStyle? _hintStyle;
    private GUIStyle? _cancelLabelStyle;

    private void Awake()
    {
        _selectedIndex = PlayerPrefs.GetInt(EmoteWheelRuntime.PlayerPrefsSelectedIndexKey, 0);
        _selectedIndexRaw = _selectedIndex;
    }

    private void Update()
    {
        EmoteWheelRuntime.Tick();
        var player = EmoteWheelRuntime.GetLocalPlayer();
        if (player == null)
        {
            _wasOpen = false;
            _virtualMouseReady = false;
            _cancelHovered = false;
            _removeModeWasActive = false;
            _removeTargetIndex = -1;
            return;
        }

        var key = EmoteWheelRuntime.OpenKey;
        var isOpen = Input.GetKey(key);
        if (Input.GetKeyDown(key))
        {
            _wasOpen = true;
            _playedThisOpen = false;
            _cancelHovered = false;
            _removeModeWasActive = false;
            _removeTargetIndex = -1;
            ResetVirtualMouse();
            ClampSelection();
            Debug.Log($"[BetterEmoteWheel] Opened. Emotes={EmoteWheelRuntime.Count}, Layout={EmoteWheelRuntime.Layout}, Key={key}");
        }

        if (isOpen)
        {
            HandleVirtualMouse();
            HandleScroll();
            HandleKeyboardMove(EmoteWheelRuntime.Layout);
        }

        if (_wasOpen && Input.GetKeyUp(key))
        {
            if (!_playedThisOpen && !_cancelHovered)
            {
                if (_removeModeWasActive && _removeTargetIndex >= 0)
                {
                    RemoveIndex(_removeTargetIndex);
                }
                else if (Input.GetKey(EmoteWheelRuntime.RemoveKey))
                {
                    RemoveSelected();
                }
                else
                {
                    PlaySelected();
                }
            }

            _wasOpen = false;
            _virtualMouseReady = false;
            _cancelHovered = false;
            _removeModeWasActive = false;
            _removeTargetIndex = -1;
        }
    }

    private void OnGUI()
    {
        if (EmoteWheelRuntime.GetLocalPlayer() == null || !Input.GetKey(EmoteWheelRuntime.OpenKey))
        {
            return;
        }

        EnsureStyles();
        ClampSelection();
        _cancelHovered = false;
        _removeTargetIndex = -1;
        _directionalTargetIndex = -1;
        _directionalTargetScore = float.MaxValue;

        var count = EmoteWheelRuntime.Count;
        if (count <= 0)
        {
            DrawEmptyState();
            ApplyDirectionalSelection();
        DrawVirtualMouseCursor();
            return;
        }

        switch (EmoteWheelRuntime.Layout)
        {
            case EmoteWheelLayout.Circle:
                DrawCircle(count);
                break;
            case EmoteWheelLayout.HorizontalList:
                DrawHorizontalList(count);
                break;
            case EmoteWheelLayout.VerticalList:
                DrawVerticalList(count);
                break;
            default:
                DrawGrid(count);
                break;
        }

        DrawVirtualMouseCursor();
    }

    private void ResetVirtualMouse()
    {
        _virtualMousePosition = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
        _virtualMouseReady = true;
    }

    private void HandleVirtualMouse()
    {
        if (!_virtualMouseReady) ResetVirtualMouse();
        var mouseDelta = new Vector2(Input.GetAxisRaw("Mouse X"), -Input.GetAxisRaw("Mouse Y")) * VirtualMouseSensitivity;
        if (mouseDelta.sqrMagnitude <= 0.0001f) return;
        _virtualMousePosition += mouseDelta;
        _virtualMousePosition.x = Mathf.Clamp(_virtualMousePosition.x, 0f, Screen.width);
        _virtualMousePosition.y = Mathf.Clamp(_virtualMousePosition.y, 0f, Screen.height);
    }

    private void HandleScroll()
    {
        var wheel = Input.GetAxis("Mouse ScrollWheel");
        if (Mathf.Abs(wheel) < 0.001f) return;
        _cancelHovered = false;
        _selectedIndexRaw -= wheel * 1.5f;
        _selectedIndex = WrapIndex(Mathf.RoundToInt(_selectedIndexRaw), EmoteWheelRuntime.Count);
        PlayerPrefs.SetInt(EmoteWheelRuntime.PlayerPrefsSelectedIndexKey, _selectedIndex);
    }

    private void HandleKeyboardMove(EmoteWheelLayout layout)
    {
        if (EmoteWheelRuntime.Count <= 0) return;
        var delta = 0;
        if (Input.GetKeyDown(KeyCode.RightArrow) || Input.GetKeyDown(KeyCode.D)) delta = 1;
        else if (Input.GetKeyDown(KeyCode.LeftArrow) || Input.GetKeyDown(KeyCode.A)) delta = -1;
        else if (Input.GetKeyDown(KeyCode.DownArrow) || Input.GetKeyDown(KeyCode.S)) delta = layout == EmoteWheelLayout.Grid3x3 ? 3 : 1;
        else if (Input.GetKeyDown(KeyCode.UpArrow) || Input.GetKeyDown(KeyCode.W)) delta = layout == EmoteWheelLayout.Grid3x3 ? -3 : -1;
        if (delta == 0) return;
        _cancelHovered = false;
        SelectIndex(WrapIndex(_selectedIndex + delta, EmoteWheelRuntime.Count));
    }

    private void ClampSelection()
    {
        var count = EmoteWheelRuntime.Count;
        if (count <= 0)
        {
            _selectedIndex = 0;
            _selectedIndexRaw = 0f;
            return;
        }
        _selectedIndex = WrapIndex(_selectedIndex, count);
        _selectedIndexRaw = _selectedIndex;
    }

    private static int WrapIndex(int index, int count)
    {
        if (count <= 0) return 0;
        var wrapped = index % count;
        if (wrapped < 0) wrapped += count;
        return wrapped;
    }

    private void DrawGrid(int count)
    {
        var pageStart = (_selectedIndex / GridPageSize) * GridPageSize;
        var visibleCount = Mathf.Min(GridPageSize, count - pageStart);
        var panelWidth = 3f * CardWidth + 2f * CardGap;
        var panelHeight = 3f * CardHeight + 2f * CardGap;
        var startX = Screen.width * 0.5f - panelWidth * 0.5f;
        var startY = Screen.height * 0.5f - panelHeight * 0.5f;

        for (var i = 0; i < visibleCount; i++)
        {
            var slot = GridSlotOrder[i];
            var rect = new Rect(startX + slot.x * (CardWidth + CardGap), startY + slot.y * (CardHeight + CardGap), CardWidth, CardHeight);
            DrawEmoteCard(rect, pageStart + i);
        }

        DrawCancelButton(new Rect(startX + CardWidth + CardGap, startY + CardHeight + CardGap, CardWidth, CardHeight));

        if (count > GridPageSize && _hintStyle != null)
        {
            var totalPages = Mathf.CeilToInt(count / (float)GridPageSize);
            var page = _selectedIndex / GridPageSize + 1;
            GUI.Label(new Rect(0f, startY + panelHeight + 12f, Screen.width, 26f), $"{page}/{totalPages}  ·  mouse / scroll / WASD", _hintStyle);
        }
    }

    private void DrawHorizontalList(int count)
    {
        var visibleCount = Mathf.Min(HorizontalVisibleCount, count);
        var startIndex = Mathf.Clamp(_selectedIndex - visibleCount / 2, 0, Mathf.Max(0, count - visibleCount));
        var leftCount = visibleCount / 2;
        var rightCount = visibleCount - leftCount;
        var leftWidth = leftCount <= 0 ? 0f : leftCount * CardWidth + (leftCount - 1) * CardGap;
        var centerGap = CancelSize + 28f;
        var centerX = Screen.width * 0.5f;
        var y = Screen.height * 0.5f - CardHeight * 0.5f;
        var leftStartX = centerX - centerGap * 0.5f - leftWidth;

        for (var i = 0; i < leftCount; i++)
            DrawEmoteCard(new Rect(leftStartX + i * (CardWidth + CardGap), y, CardWidth, CardHeight), startIndex + i);

        DrawCancelButton(new Rect(centerX - CancelSize * 0.5f, Screen.height * 0.5f - CancelSize * 0.5f, CancelSize, CancelSize));

        var rightStartX = centerX + centerGap * 0.5f;
        for (var i = 0; i < rightCount; i++)
            DrawEmoteCard(new Rect(rightStartX + i * (CardWidth + CardGap), y, CardWidth, CardHeight), startIndex + leftCount + i);

        if (_hintStyle != null) GUI.Label(new Rect(0f, y + CardHeight + 12f, Screen.width, 26f), "move to center X to cancel", _hintStyle);
    }

    private void DrawVerticalList(int count)
    {
        var visibleCount = Mathf.Min(VerticalVisibleCount, count);
        var startIndex = Mathf.Clamp(_selectedIndex - visibleCount / 2, 0, Mathf.Max(0, count - visibleCount));
        var topCount = visibleCount / 2;
        var bottomCount = visibleCount - topCount;
        var topHeight = topCount <= 0 ? 0f : topCount * CardHeight + (topCount - 1) * CardGap;
        var centerGap = CancelSize + 28f;
        var x = Screen.width * 0.5f - CardWidth * 0.5f;
        var centerY = Screen.height * 0.5f;
        var topStartY = centerY - centerGap * 0.5f - topHeight;

        for (var i = 0; i < topCount; i++)
            DrawEmoteCard(new Rect(x, topStartY + i * (CardHeight + CardGap), CardWidth, CardHeight), startIndex + i);

        DrawCancelButton(new Rect(Screen.width * 0.5f - CancelSize * 0.5f, centerY - CancelSize * 0.5f, CancelSize, CancelSize));

        var bottomStartY = centerY + centerGap * 0.5f;
        for (var i = 0; i < bottomCount; i++)
            DrawEmoteCard(new Rect(x, bottomStartY + i * (CardHeight + CardGap), CardWidth, CardHeight), startIndex + topCount + i);

        if (_hintStyle != null) GUI.Label(new Rect(0f, bottomStartY + bottomCount * (CardHeight + CardGap) + 12f, Screen.width, 26f), "move to center X to cancel", _hintStyle);
    }

    private void DrawCircle(int count)
    {
        var center = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
        var selectedPoint = center;
        var angleStep = 360f / Mathf.Max(count, 1);
        for (var i = 0; i < count; i++)
        {
            var angle = -90f + i * angleStep;
            var rad = angle * Mathf.Deg2Rad;
            var iconCenter = center + new Vector2(Mathf.Cos(rad), Mathf.Sin(rad)) * CircleRadius;
            DrawEmoteCard(new Rect(iconCenter.x - CardWidth * 0.5f, iconCenter.y - CardHeight * 0.5f, CardWidth, CardHeight), i);
            if (i == _selectedIndex) selectedPoint = iconCenter;
        }
        DrawCancelButton(new Rect(center.x - CancelSize * 0.5f, center.y - CancelSize * 0.5f, CancelSize, CancelSize));
        if (!_cancelHovered) DrawLine(Vector2.Lerp(center, selectedPoint, 0.32f), Vector2.Lerp(center, selectedPoint, 0.76f), new Color(1f, 1f, 1f, 0.42f), 3f);
    }

    private void DrawEmoteCard(Rect rect, int absoluteIndex)
    {
        var mouse = GetSelectionMousePosition();
        var center = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
        var fromCenter = mouse - center;

        var hovered = rect.Contains(mouse);
        var canDirectionSelect = fromCenter.magnitude > DirectionSelectDeadZone;
        var rectCenter = new Vector2(rect.x + rect.width * 0.5f, rect.y + rect.height * 0.5f);
        var score = (mouse - rectCenter).sqrMagnitude;

        // Big invisible zone: you do not need to hit the icon/card exactly.
        // Move the cursor in the direction of an emote and the nearest emote is selected.
        if (canDirectionSelect && score < DirectionSelectMaxDistance * DirectionSelectMaxDistance && score < _directionalTargetScore)
        {
            _directionalTargetScore = score;
            _directionalTargetIndex = absoluteIndex;
        }

        var removeMode = Input.GetKey(EmoteWheelRuntime.RemoveKey);
        var isSelected = absoluteIndex == _selectedIndex && !_cancelHovered;

        if (hovered)
        {
            _cancelHovered = false;
            SelectIndex(absoluteIndex);
            isSelected = true;
        }

        var isDirectionTarget = _directionalTargetIndex == absoluteIndex;
        var isDeleteTarget = removeMode && (hovered || isSelected || isDirectionTarget);
        if (isDeleteTarget)
        {
            _removeModeWasActive = true;
            _removeTargetIndex = absoluteIndex;
        }

        if (isDeleteTarget && _lineTexture != null)
        {
            var oldColor = GUI.color;
            GUI.color = new Color(1f, 0.05f, 0.05f, 0.35f);
            GUI.DrawTexture(rect, _lineTexture);
            GUI.color = oldColor;
        }

        var icon = EmoteWheelRuntime.GetIcon(absoluteIndex);
        var iconScale = isSelected ? 1.12f : 1f;
        var iconDrawSize = IconSize * iconScale;
        var iconRect = new Rect(
            rect.x + rect.width * 0.5f - iconDrawSize * 0.5f,
            rect.y + 8f + (IconSize - iconDrawSize) * 0.5f,
            iconDrawSize,
            iconDrawSize);

        if (icon != null)
        {
            var oldColor = GUI.color;
            GUI.color = isDeleteTarget ? new Color(1f, 0.42f, 0.42f, 1f) : (isSelected ? Color.white : new Color(1f, 1f, 1f, 0.88f));
            GUI.DrawTexture(iconRect, icon, ScaleMode.ScaleToFit, true);
            GUI.color = oldColor;
        }
        else if (_smallLabelStyle != null)
        {
            GUI.Label(iconRect, "?", _smallLabelStyle);
        }

        if (_smallLabelStyle != null)
        {
            var labelStyle = new GUIStyle(_smallLabelStyle);
            labelStyle.normal.textColor = isDeleteTarget ? new Color(1f, 0.28f, 0.28f, 1f) : (isSelected ? Color.white : new Color(1f, 1f, 1f, 0.82f));
            labelStyle.wordWrap = true;
            labelStyle.clipping = TextClipping.Overflow;

            var labelRect = new Rect(rect.x + 3f, rect.yMax - 44f, rect.width - 6f, 40f);
            GUI.Label(labelRect, Shorten(EmoteWheelRuntime.GetDisplayName(absoluteIndex), 28), labelStyle);
        }

        if (!hovered)
        {
            return;
        }

        if (removeMode)
        {
            // If the wheel key is a mouse button, GetKeyUp(key) handles removal in Update.
            // If the user clicks/releases mouse while the emote is red, remove it here too.
            if (Input.GetMouseButtonUp(0) || Input.GetMouseButtonDown(0) ||
                Event.current.type == EventType.MouseUp ||
                Event.current.type == EventType.MouseDown)
            {
                RemoveIndex(absoluteIndex);
                _playedThisOpen = true;

                if (Event.current.type == EventType.MouseUp || Event.current.type == EventType.MouseDown)
                {
                    Event.current.Use();
                }
            }

            return;
        }

        if (IsMouseConfirmPressed())
        {
            PlaySelected();
            _playedThisOpen = true;
            if (Event.current.type == EventType.MouseDown) Event.current.Use();
        }
    }

    private void ApplyDirectionalSelection()
    {
        if (_cancelHovered || _directionalTargetIndex < 0)
        {
            return;
        }

        SelectIndex(_directionalTargetIndex);

        if (Input.GetKey(EmoteWheelRuntime.RemoveKey))
        {
            _removeModeWasActive = true;
            _removeTargetIndex = _directionalTargetIndex;

            if (Input.GetMouseButtonUp(0) || Input.GetMouseButtonDown(0) ||
                Event.current.type == EventType.MouseUp ||
                Event.current.type == EventType.MouseDown)
            {
                RemoveIndex(_directionalTargetIndex);
                _playedThisOpen = true;

                if (Event.current.type == EventType.MouseUp || Event.current.type == EventType.MouseDown)
                {
                    Event.current.Use();
                }
            }
        }
    }

    private void DrawCancelButton(Rect rect)
    {
        var mouse = GetSelectionMousePosition();
        var hovered = rect.Contains(mouse);
        if (hovered) _cancelHovered = true;

        if (_centerLabelStyle != null)
        {
            var label = hovered ? "CANCEL" : EmoteWheelRuntime.GetDisplayName(_selectedIndex);
            var labelRect = new Rect(0f, rect.y - 38f, Screen.width, 32f);
            GUI.Label(labelRect, label, _centerLabelStyle);
        }

        if (_hintStyle != null && Input.GetKey(EmoteWheelRuntime.RemoveKey))
        {
            GUI.Label(new Rect(0f, rect.yMax + 16f, Screen.width, 24f), "aim toward an emote and release the wheel key to remove it", _hintStyle);
        }

        var color = hovered ? new Color(1f, 0.3f, 0.3f, 0.95f) : new Color(1f, 1f, 1f, 0.72f);
        var pad = 12f;
        DrawLine(new Vector2(rect.x + pad, rect.y + pad), new Vector2(rect.xMax - pad, rect.yMax - pad), color, 3.5f);
        DrawLine(new Vector2(rect.xMax - pad, rect.y + pad), new Vector2(rect.x + pad, rect.yMax - pad), color, 3.5f);

        if (_cancelLabelStyle != null)
        {
            var oldColor = GUI.color;
            GUI.color = color;
            GUI.Label(new Rect(rect.x - 18f, rect.yMax - 2f, rect.width + 36f, 20f), hovered ? "CANCEL" : "NONE", _cancelLabelStyle);
            GUI.color = oldColor;
        }
    }

    private Vector2 GetSelectionMousePosition() => Cursor.lockState == CursorLockMode.Locked || _virtualMouseReady ? _virtualMousePosition : Event.current.mousePosition;
    private static bool IsMouseConfirmPressed() => Input.GetMouseButtonDown(0) || (Event.current.type == EventType.MouseDown && Event.current.button == 0);

    private void SelectIndex(int index)
    {
        if (_selectedIndex == index) return;
        _selectedIndex = index;
        _selectedIndexRaw = index;
        PlayerPrefs.SetInt(EmoteWheelRuntime.PlayerPrefsSelectedIndexKey, _selectedIndex);
    }

    private void DrawVirtualMouseCursor()
    {
        if (_lineTexture == null || !_virtualMouseReady) return;
        var oldColor = GUI.color;
        GUI.color = new Color(1f, 1f, 1f, 0.92f);
        GUI.DrawTexture(new Rect(_virtualMousePosition.x - VirtualMouseDotSize * 0.5f, _virtualMousePosition.y - VirtualMouseDotSize * 0.5f, VirtualMouseDotSize, VirtualMouseDotSize), _lineTexture);
        GUI.color = oldColor;
    }

    private void DrawCenterTitle(int count)
    {
        if (_centerLabelStyle == null || count <= 0) return;
        GUI.Label(new Rect(0f, Screen.height * 0.5f - 18f, Screen.width, 36f), _cancelHovered ? "CANCEL" : EmoteWheelRuntime.GetDisplayName(_selectedIndex), _centerLabelStyle);
    }

    private void DrawEmptyState()
    {
        if (_centerLabelStyle == null || _hintStyle == null) return;
        GUI.Label(new Rect(0f, Screen.height * 0.5f - 38f, Screen.width, 36f), "NO APPLIED EMOTES", _centerLabelStyle);
        GUI.Label(new Rect(0f, Screen.height * 0.5f + 2f, Screen.width, 42f), "Use emote books first. The wheel shows only applied emotes.", _hintStyle);
    }

    private void RemoveIndex(int index)
    {
        if (EmoteWheelRuntime.Count <= 0)
        {
            return;
        }

        index = Mathf.Clamp(index, 0, EmoteWheelRuntime.Count - 1);
        if (!EmoteWheelRuntime.RemoveVisibleEmote(index))
        {
            return;
        }

        var newCount = EmoteWheelRuntime.Count;
        if (newCount > 0)
        {
            SelectIndex(Mathf.Clamp(index, 0, newCount - 1));
        }
        else
        {
            _selectedIndex = 0;
            _selectedIndexRaw = 0f;
        }

        _playedThisOpen = true;
        _removeModeWasActive = false;
        _removeTargetIndex = -1;
    }

    private void RemoveSelected()
    {
        RemoveIndex(_selectedIndex);
    }

    private void PlaySelected() => _playedThisOpen = !_cancelHovered && EmoteWheelRuntime.PlayEmote(_selectedIndex);

    private void EnsureStyles()
    {
        _lineTexture ??= MakeSolidTexture(Color.white);
        if (_centerLabelStyle == null)
        {
            _centerLabelStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = 24, fontStyle = FontStyle.Bold };
            _centerLabelStyle.normal.textColor = Color.white;
        }
        if (_smallLabelStyle == null)
        {
            _smallLabelStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = 11, fontStyle = FontStyle.Bold, clipping = TextClipping.Overflow, wordWrap = true };
            _smallLabelStyle.normal.textColor = Color.white;
        }
        if (_hintStyle == null)
        {
            _hintStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = 14 };
            _hintStyle.normal.textColor = Color.white;
        }
        if (_cancelLabelStyle == null)
        {
            _cancelLabelStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = 12, fontStyle = FontStyle.Bold };
            _cancelLabelStyle.normal.textColor = Color.white;
        }
    }

    private static string Shorten(string text, int maxLength) => string.IsNullOrEmpty(text) || text.Length <= maxLength ? text : text.Substring(0, Mathf.Max(0, maxLength - 1)) + "…";

    private static Texture2D MakeSolidTexture(Color color)
    {
        var texture = new Texture2D(1, 1, TextureFormat.RGBA32, false);
        texture.SetPixel(0, 0, color);
        texture.Apply();
        return texture;
    }

    private void DrawLine(Vector2 pointA, Vector2 pointB, Color color, float width)
    {
        if (_lineTexture == null) return;
        var diff = pointB - pointA;
        var angle = Mathf.Atan2(diff.y, diff.x) * Mathf.Rad2Deg;
        var length = diff.magnitude;
        var matrix = GUI.matrix;
        var guiColor = GUI.color;
        GUI.color = color;
        GUIUtility.RotateAroundPivot(angle, pointA);
        GUI.DrawTexture(new Rect(pointA.x, pointA.y, length, width), _lineTexture);
        GUI.matrix = matrix;
        GUI.color = guiColor;
    }
}
