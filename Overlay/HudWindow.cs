using System;
using UnityEngine;

namespace DvMod.HeadsUpDisplay
{
    /// <summary>A passive game overlay with explicit header/grip input, independent of Mod Toolbar.</summary>
    internal sealed class HudWindow
    {
        private readonly float minimumWidth;
        private readonly float minimumHeight;
        private int control;
        private bool resizing;
        private Vector2 startMouse;
        private Rect startRect;
        private Rect frameRect;
        private Rect bodyRect;
        private Vector2 scroll;
        private float bodyHeight;
        private Vector2 contentSize;
        private string shownTitle = "", header = "";
        private bool shownLocked;
        private string firstAction = "", secondAction = "";
        private float firstActionWidth, secondActionWidth;
        private int actionFont;
        public float VisibleContentTop => scroll.y;
        public float VisibleContentBottom => scroll.y + bodyHeight;
        public bool OwnsInput => control != 0 && GUIUtility.hotControl == control;

        public HudWindow(float minimumWidth, float minimumHeight = 120) { this.minimumWidth = minimumWidth; this.minimumHeight = minimumHeight; }
        public Rect Clamp(Rect rect)
        {
            var bounds = WindowGeometry.Clamp(rect.x, rect.y, rect.width, rect.height,
                Screen.width, Screen.height, minimumWidth, minimumHeight);
            return new Rect((float)bounds.X, (float)bounds.Y, (float)bounds.Width, (float)bounds.Height);
        }
        public Rect TopRight(Rect rect)
        {
            var bounds = WindowGeometry.TopRight(rect.width, rect.height, Screen.width, Screen.height, minimumWidth, minimumHeight);
            return new Rect((float)bounds.X, (float)bounds.Y, (float)bounds.Width, (float)bounds.Height);
        }
        public void Release()
        {
            if (OwnsInput) GUIUtility.hotControl = 0;
            control = 0;
        }
        /// <summary>Paint-only status panel, anchored to the viewport rather than its scroll content.</summary>
        public void DrawFooter(string[] lines, float lineHeight, float content)
        {
            if (Event.current.type != EventType.Repaint) return;
            var pad = Styles.Padding;
            var height = Mathf.Min(bodyRect.height, lines.Length * lineHeight + pad * 2);
            // Leave the existing scrollbar and corner grip visible and usable.
            var footer = new Rect(bodyRect.x, bodyRect.yMax - height, Mathf.Max(1, bodyRect.width - 22), height);
            var savedColor = GUI.color;
            GUI.BeginGroup(footer);
            try
            {
                GUI.color = Color.black;
                GUI.DrawTexture(new Rect(0, 0, footer.width, footer.height), Texture2D.whiteTexture);
                GUI.color = new Color(1, 1, 1, content);
                for (var index = 0; index < lines.Length; index++)
                    GUI.Label(new Rect(pad, pad + index * lineHeight, Mathf.Max(1, footer.width - pad * 2), lineHeight),
                        lines[index], Styles.richText);
            }
            finally { GUI.EndGroup(); GUI.color = savedColor; }
        }
        private void MeasureActions(string first, string second)
        {
            var font = Styles.button.fontSize;
            if (font == actionFont && first == firstAction && second == secondAction) return;
            actionFont = font; firstAction = first; secondAction = second;
            firstActionWidth = string.IsNullOrEmpty(first) ? 0 : Styles.ButtonWidth(first);
            secondActionWidth = string.IsNullOrEmpty(second) ? 0 : Styles.ButtonWidth(second);
        }
        private string Header(string title, bool locked)
        {
            if (header.Length == 0 || title != shownTitle || locked != shownLocked)
            {
                shownTitle = title; shownLocked = locked;
                header = title + (locked ? "  [locked]" : "  [drag header]");
            }
            return header;
        }
        /// <summary>
        /// Draws the window. Header actions are optional: a detached window carries none, so every
        /// attach and detach control stays together on the main window.
        /// </summary>
        public void Draw(ref Rect savedRect, string title, float background, float content,
            bool locked, bool allowStart, Action drawContent, string actionLabel = "",
            Action? headerAction = null, string secondActionLabel = "", Action? secondHeaderAction = null,
            float minimumBodyHeight = 0, int trimHeaderBottom = 0)
        {
            if (string.IsNullOrEmpty(actionLabel) && !string.IsNullOrEmpty(secondActionLabel))
            {
                actionLabel = secondActionLabel; headerAction = secondHeaderAction ?? headerAction; secondActionLabel = "";
            }
            MeasureActions(actionLabel, secondActionLabel);
            var ev = Event.current;
            var id = GUIUtility.GetControlID(FocusType.Passive);
            var pad = Styles.Padding;
            var headerHeight = Styles.noWrapBold.fontSize + pad * 2 + 4 - Mathf.Min(pad, trimHeaderBottom);
            var secondRow = !string.IsNullOrEmpty(secondActionLabel);
            var titleHeight = headerHeight;
            if (secondRow) headerHeight += titleHeight;
            // A fixed footer must still leave room to read events at the smallest window size.
            savedRect.height = Mathf.Max(savedRect.height, headerHeight + pad * 2 + minimumBodyHeight);
            savedRect = Clamp(savedRect);
            if (Event.current.type == EventType.Layout) frameRect = savedRect;
            // Widths follow the font, so a small font gives a small button rather than the
            // skin's default, and the title keeps whatever room is left.
            var fontSize = Styles.noWrapBold.fontSize;
            var actionWidth = string.IsNullOrEmpty(actionLabel) ? 0 : Mathf.Min(frameRect.width - fontSize * 3,
                Mathf.Max(fontSize * 3, firstActionWidth));
            var actionRect = new Rect(frameRect.xMax - actionWidth - pad, frameRect.y + pad / 2 + 1,
                actionWidth, headerHeight - pad - 2);
            var secondRect = new Rect();
            if (secondRow)
            {
                // Two actions sit on their own row, each no wider than it needs, centred together.
                var gap = Mathf.Max(4, fontSize / 2);
                var widest = Mathf.Max(firstActionWidth, secondActionWidth);
                actionWidth = Mathf.Min(widest, Mathf.Max(fontSize * 3, (frameRect.width - gap - pad * 2) / 2));
                var left = frameRect.x + Mathf.Max(pad, (frameRect.width - (actionWidth * 2 + gap)) / 2);
                actionRect = new Rect(left, frameRect.y + titleHeight + 1, actionWidth, titleHeight - pad - 2);
                secondRect = new Rect(actionRect.xMax + gap, actionRect.y, actionWidth, actionRect.height);
            }
            var mouseFree = Cursor.visible && Cursor.lockState != CursorLockMode.Locked;
            if (locked || !mouseFree) Release();
            else if (ev.type == EventType.MouseDown && ev.button == 0 && GUIUtility.hotControl == 0 && allowStart)
            {
                var grip = new Rect(frameRect.xMax - 20, frameRect.yMax - 20, 20, 20);
                var header = new Rect(frameRect.x, frameRect.y, frameRect.width, headerHeight);
                if (grip.Contains(ev.mousePosition) || (header.Contains(ev.mousePosition)
                    && (actionWidth == 0 || !actionRect.Contains(ev.mousePosition)) && !secondRect.Contains(ev.mousePosition)))
                {
                    resizing = grip.Contains(ev.mousePosition);
                    startRect = savedRect; startMouse = ev.mousePosition;
                    control = id; GUIUtility.hotControl = id; ev.Use();
                }
            }
            else if (OwnsInput)
            {
                if (ev.type == EventType.MouseDrag)
                {
                    var delta = ev.mousePosition - startMouse;
                    if (resizing)
                    {
                        var resized = WindowGeometry.Resize(new WindowBounds(startRect.x, startRect.y, startRect.width, startRect.height),
                            delta.x, delta.y, Screen.width, Screen.height, minimumWidth, minimumHeight);
                        savedRect = new Rect((float)resized.X, (float)resized.Y, (float)resized.Width, (float)resized.Height);
                    }
                    else savedRect = Clamp(new Rect(startRect.position + delta, startRect.size));
                    ev.Use();
                }
                else if (ev.type == EventType.MouseUp && ev.button == 0)
                { Release(); Main.RequestSettingsSave(); ev.Use(); }
            }
            var savedColor = GUI.color;
            var savedEnabled = GUI.enabled;
            var eventType = ev.type;
            var suppressInput = !mouseFree && (ev.isMouse || ev.isKey || ev.type == EventType.ScrollWheel);
            try
            {
                GUI.color = new Color(0.025f, 0.035f, 0.045f, background);
                if (ev.type == EventType.Repaint) GUI.DrawTexture(frameRect, Texture2D.whiteTexture);
                GUI.color = new Color(1, 1, 1, content);
                GUI.Label(new Rect(frameRect.x + pad + 2, frameRect.y + pad,
                        Mathf.Max(1, frameRect.width - (secondRow ? pad * 2 + 4 : actionWidth + pad * 2 + 8)), titleHeight - pad),
                    Header(title, locked), Styles.noWrapBold);
                if (!locked) GUI.Label(new Rect(frameRect.xMax - 19, frameRect.yMax - 21, 19, 20), "↘", Styles.noWrapBold);
                // The action is outside the scroll view and the drag hit area. Keep it usable when geometry is locked.
                // Ignore driving input before drawing any interactive controls, then restore it for the game.
                if (suppressInput) ev.type = EventType.Ignore;
                GUI.enabled = savedEnabled && mouseFree && (allowStart || OwnsInput);
                if (!string.IsNullOrEmpty(actionLabel) && GUI.Button(actionRect, actionLabel, Styles.button))
                    headerAction?.Invoke();
                if (secondRow && GUI.Button(secondRect, secondActionLabel, Styles.button)) secondHeaderAction?.Invoke();
                GUI.enabled = savedEnabled;
                bodyHeight = Mathf.Max(1, frameRect.height - headerHeight - pad * 2);
                var bodyWidth = Mathf.Max(1, frameRect.width - pad * 2);
                bodyRect = new Rect(frameRect.x + pad, frameRect.y + headerHeight, bodyWidth, bodyHeight);
                // Content is passive: Layout measures it, Repaint paints it and input skips it.
                if (ev.type == EventType.Layout)
                {
                    HudFlow.Begin();
                    drawContent();
                    contentSize = new Vector2(HudFlow.Width, HudFlow.Height);
                }
                GUI.BeginGroup(bodyRect);
                scroll = GUI.BeginScrollView(new Rect(0, 0, bodyWidth, bodyHeight), scroll,
                    new Rect(0, 0, contentSize.x, contentSize.y));
                if (ev.type == EventType.Repaint)
                {
                    HudFlow.Begin();
                    drawContent();
                }
                GUI.EndScrollView();
                GUI.EndGroup();
            }
            finally
            {
                if (suppressInput) ev.type = eventType;
                GUI.color = savedColor;
                GUI.enabled = savedEnabled;
            }
        }
    }
}
