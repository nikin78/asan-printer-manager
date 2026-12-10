using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace AsanPrinterManager.UI
{
    public enum ButtonVariant
    {
        Primary = 0,
        SoftTeal = 1,
        Secondary = 2,
        Orange = 3,
        SoftOrange = 4,
        HeaderUtil = 5,
        ToggleChip = 6,
        PageTab = 7
    }

    public sealed class AsanButton : Button
    {
        private ButtonVariant _variant = ButtonVariant.Secondary;
        private bool _isToggled;
        private string _disabledReason = string.Empty;
        private bool _hovered;

        public ButtonVariant Variant
        {
            get { return _variant; }
            set
            {
                _variant = value;
                ApplyStyleProperties();
                Invalidate();
            }
        }

        public bool IsToggled
        {
            get { return _isToggled; }
            set
            {
                _isToggled = value;
                ApplyStyleProperties();
                Invalidate();
            }
        }

        public string DisabledReason
        {
            get { return _disabledReason; }
            set { _disabledReason = value ?? string.Empty; }
        }

        public AsanButton()
        {
            FlatStyle = FlatStyle.Flat;
            UseVisualStyleBackColor = false;
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            ApplyStyleProperties();
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            _hovered = true;
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _hovered = false;
            Invalidate();
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            base.OnEnabledChanged(e);
            Cursor = Enabled ? Cursors.Hand : Cursors.Default;
            ApplyStyleProperties();
            Invalidate();
        }

        private void ApplyStyleProperties()
        {
            FlatAppearance.BorderSize = 0;
            if (!Enabled)
            {
                Font = UiTheme.FontBody;
                ForeColor = UiTheme.DisabledFg;
                BackColor = UiTheme.DisabledBg;
                return;
            }

            switch (_variant)
            {
                case ButtonVariant.Primary:
                    Font = UiTheme.FontBodyBold;
                    ForeColor = Color.White;
                    BackColor = UiTheme.AsanGreen;
                    break;
                case ButtonVariant.SoftTeal:
                    Font = UiTheme.FontBodyBold;
                    ForeColor = UiTheme.OkText;
                    BackColor = UiTheme.OkBg;
                    break;
                case ButtonVariant.Orange:
                    Font = UiTheme.FontBodyBold;
                    ForeColor = Color.White;
                    BackColor = UiTheme.AsanOrange;
                    break;
                case ButtonVariant.SoftOrange:
                    Font = UiTheme.FontBodyBold;
                    ForeColor = UiTheme.WarnText;
                    BackColor = UiTheme.WarnBg;
                    break;
                case ButtonVariant.HeaderUtil:
                    Font = UiTheme.FontSmallBold;
                    ForeColor = Color.White;
                    BackColor = UiTheme.HeaderUtilBg;
                    break;
                case ButtonVariant.ToggleChip:
                    Font = _isToggled ? UiTheme.FontSmallBold : UiTheme.FontSmall;
                    ForeColor = _isToggled ? Color.White : UiTheme.InkPrimary;
                    BackColor = _isToggled ? UiTheme.AsanGreen : UiTheme.CardBg;
                    break;
                case ButtonVariant.PageTab:
                    Font = _isToggled ? UiTheme.FontTabActive : UiTheme.FontTabInactive;
                    ForeColor = _isToggled ? UiTheme.AsanDeep : UiTheme.InkSecondary;
                    BackColor = _isToggled ? UiTheme.CardBg : UiTheme.TabInactiveBg;
                    break;
                default:
                    Font = UiTheme.FontBodyBold;
                    ForeColor = UiTheme.InkPrimary;
                    BackColor = UiTheme.CardBg;
                    break;
            }
        }

        protected override void OnPaint(PaintEventArgs pevent)
        {
            Graphics g = pevent.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle rect = new Rectangle(0, 0, Width - 1, Height - 1);

            Color fillColor;
            Color borderColor;
            Color textColor;
            Font textFont;
            bool dashed = false;

            if (!Enabled)
            {
                fillColor = UiTheme.DisabledBg;
                borderColor = UiTheme.DisabledBorder;
                textColor = UiTheme.DisabledFg;
                textFont = (_variant == ButtonVariant.ToggleChip || _variant == ButtonVariant.HeaderUtil)
                    ? UiTheme.FontSmall
                    : UiTheme.FontBody;
                dashed = true;
            }
            else
            {
                textFont = Font;
                switch (_variant)
                {
                    case ButtonVariant.Primary:
                        fillColor = _hovered ? UiTheme.AsanDeep : UiTheme.AsanGreen;
                        borderColor = UiTheme.AsanDeep;
                        textColor = Color.White;
                        break;
                    case ButtonVariant.SoftTeal:
                        fillColor = _hovered ? Color.FromArgb(207, 232, 230) : UiTheme.OkBg;
                        borderColor = UiTheme.OkBorder;
                        textColor = UiTheme.OkText;
                        break;
                    case ButtonVariant.Orange:
                        fillColor = _hovered ? UiTheme.AsanOrangeDeep : UiTheme.AsanOrange;
                        borderColor = UiTheme.AsanOrangeDeep;
                        textColor = Color.White;
                        break;
                    case ButtonVariant.SoftOrange:
                        fillColor = _hovered ? Color.FromArgb(254, 228, 194) : UiTheme.WarnBg;
                        borderColor = UiTheme.WarnBorder;
                        textColor = UiTheme.WarnText;
                        break;
                    case ButtonVariant.HeaderUtil:
                        fillColor = _hovered ? Color.FromArgb(24, 134, 136) : UiTheme.HeaderUtilBg;
                        borderColor = UiTheme.HeaderUtilBorder;
                        textColor = Color.White;
                        break;
                    case ButtonVariant.ToggleChip:
                        fillColor = _isToggled
                            ? (_hovered ? UiTheme.AsanDeep : UiTheme.AsanGreen)
                            : (_hovered ? UiTheme.RowAltBg : UiTheme.CardBg);
                        borderColor = _isToggled ? UiTheme.AsanDeep : UiTheme.BorderBtn;
                        textColor = _isToggled ? Color.White : UiTheme.InkPrimary;
                        textFont = _isToggled ? UiTheme.FontSmallBold : UiTheme.FontSmall;
                        break;
                    case ButtonVariant.PageTab:
                        fillColor = _isToggled
                            ? UiTheme.CardBg
                            : (_hovered ? Color.FromArgb(228, 240, 239) : UiTheme.TabInactiveBg);
                        borderColor = UiTheme.Border;
                        textColor = _isToggled ? UiTheme.AsanDeep : UiTheme.InkSecondary;
                        textFont = _isToggled ? UiTheme.FontTabActive : UiTheme.FontTabInactive;
                        break;
                    default:
                        fillColor = _hovered ? UiTheme.RowAltBg : UiTheme.CardBg;
                        borderColor = UiTheme.BorderBtn;
                        textColor = UiTheme.InkPrimary;
                        break;
                }
            }

            using (SolidBrush bgBrush = new SolidBrush(fillColor))
            {
                g.FillRectangle(bgBrush, 0, 0, Width, Height);
            }

            if (_variant == ButtonVariant.PageTab && _isToggled && Enabled)
            {
                using (SolidBrush topBar = new SolidBrush(UiTheme.AsanGreen))
                {
                    g.FillRectangle(topBar, 0, 0, Width, 4);
                }
                using (Pen sidePen = new Pen(UiTheme.Border, 1f))
                {
                    g.DrawLine(sidePen, 0, 0, 0, Height - 1);
                    g.DrawLine(sidePen, Width - 1, 0, Width - 1, Height - 1);
                }
            }
            else
            {
                using (Pen borderPen = new Pen(borderColor, 1f))
                {
                    if (dashed)
                    {
                        borderPen.DashStyle = DashStyle.Dash;
                    }
                    g.DrawRectangle(borderPen, rect);
                }
            }

            TextFormatFlags flags = TextFormatFlags.HorizontalCenter |
                                    TextFormatFlags.VerticalCenter |
                                    TextFormatFlags.EndEllipsis;
            TextRenderer.DrawText(g, Text, textFont, new Rectangle(4, 0, Math.Max(1, Width - 8), Height), textColor, flags);

            if (Focused && ShowFocusCues)
            {
                ControlPaint.DrawFocusRectangle(g, new Rectangle(3, 3, Math.Max(1, Width - 6), Math.Max(1, Height - 6)));
            }
        }
    }

    public sealed class DisabledTooltipHelper : IDisposable
    {
        private readonly ToolTip _toolTip;
        private readonly Dictionary<Control, Control> _lastShownChild = new Dictionary<Control, Control>();

        public DisabledTooltipHelper()
        {
            _toolTip = new ToolTip();
            _toolTip.InitialDelay = 250;
            _toolTip.ReshowDelay = 120;
            _toolTip.AutoPopDelay = 7000;
            _toolTip.ShowAlways = true;
        }

        public void SetReasonTip(AsanButton button, string enabledTip, string disabledReason)
        {
            if (button == null)
            {
                return;
            }
            button.DisabledReason = disabledReason ?? string.Empty;
            if (button.Enabled)
            {
                _toolTip.SetToolTip(button, string.IsNullOrWhiteSpace(enabledTip) ? null : enabledTip);
            }
            else
            {
                _toolTip.SetToolTip(button, null);
            }
        }

        public void SetControlTip(Control control, string tipText)
        {
            if (control == null)
            {
                return;
            }
            _toolTip.SetToolTip(control, string.IsNullOrWhiteSpace(tipText) ? null : tipText);
        }

        public void AttachContainer(Control container)
        {
            if (container == null)
            {
                return;
            }
            container.MouseMove += OnContainerMouseMove;
            container.MouseLeave += OnContainerMouseLeave;
        }

        private void OnContainerMouseMove(object sender, MouseEventArgs e)
        {
            Control container = sender as Control;
            if (container == null)
            {
                return;
            }
            Control hit = container.GetChildAtPoint(e.Location, GetChildAtPointSkip.Invisible);
            AsanButton disabledBtn = hit as AsanButton;
            if (disabledBtn != null && !disabledBtn.Enabled && !string.IsNullOrWhiteSpace(disabledBtn.DisabledReason))
            {
                Control prev;
                if (!_lastShownChild.TryGetValue(container, out prev) || prev != disabledBtn)
                {
                    _lastShownChild[container] = disabledBtn;
                    _toolTip.Show(disabledBtn.DisabledReason, container, e.Location.X + 12, e.Location.Y + 18, 5000);
                }
            }
            else
            {
                ClearShown(container);
            }
        }

        private void OnContainerMouseLeave(object sender, EventArgs e)
        {
            Control container = sender as Control;
            if (container != null)
            {
                ClearShown(container);
            }
        }

        private void ClearShown(Control container)
        {
            if (_lastShownChild.ContainsKey(container))
            {
                _lastShownChild.Remove(container);
                _toolTip.Hide(container);
            }
        }

        public void Dispose()
        {
            _toolTip.Dispose();
        }
    }

    /// <summary>
    /// Single-line path/status label rendered via GDI TextRenderer with EndEllipsis and NoPrefix,
    /// preventing multi-line wrap clipping or layout overflow on long file paths and high DPI.
    /// </summary>
    public sealed class SingleLineEllipsisLabel : Label
    {
        public SingleLineEllipsisLabel()
        {
            AutoSize = false;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            using (SolidBrush bg = new SolidBrush(BackColor))
            {
                e.Graphics.FillRectangle(bg, ClientRectangle);
            }

            Rectangle textRect = new Rectangle(
                Padding.Left,
                Padding.Top,
                Math.Max(1, Width - Padding.Horizontal),
                Math.Max(1, Height - Padding.Vertical));

            TextFormatFlags flags = TextFormatFlags.SingleLine |
                                    TextFormatFlags.VerticalCenter |
                                    TextFormatFlags.Left |
                                    TextFormatFlags.EndEllipsis |
                                    TextFormatFlags.NoPrefix;
            TextRenderer.DrawText(e.Graphics, Text ?? string.Empty, Font, textRect, ForeColor, flags);
        }
    }

    public sealed class DoubleBufferedDataGridView : DataGridView
    {
        public DoubleBufferedDataGridView()
        {
            DoubleBuffered = true;
            ApplyStandardTheme();
        }

        private void ApplyStandardTheme()
        {
            BackgroundColor = UiTheme.CardBg;
            BorderStyle = BorderStyle.FixedSingle;
            CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
            GridColor = UiTheme.GridLine;
            EnableHeadersVisualStyles = false;
            AllowUserToAddRows = false;
            AllowUserToDeleteRows = false;
            AllowUserToResizeRows = false;
            RowHeadersVisible = false;
            MultiSelect = false;
            SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            AutoGenerateColumns = false;

            ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.Single;
            ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
            ColumnHeadersHeight = 34;
            ColumnHeadersDefaultCellStyle.BackColor = UiTheme.GridHeadBg;
            ColumnHeadersDefaultCellStyle.ForeColor = Color.White;
            ColumnHeadersDefaultCellStyle.Font = UiTheme.FontBodyBold;
            ColumnHeadersDefaultCellStyle.Padding = new Padding(8, 2, 8, 2);
            ColumnHeadersDefaultCellStyle.WrapMode = DataGridViewTriState.False;
            ColumnHeadersDefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleLeft;
            ColumnHeadersDefaultCellStyle.SelectionBackColor = UiTheme.GridHeadBg;
            ColumnHeadersDefaultCellStyle.SelectionForeColor = Color.White;

            RowTemplate.Height = 34;
            DefaultCellStyle.BackColor = UiTheme.CardBg;
            DefaultCellStyle.ForeColor = UiTheme.InkPrimary;
            DefaultCellStyle.Font = UiTheme.FontBody;
            DefaultCellStyle.Padding = new Padding(8, 2, 8, 2);
            DefaultCellStyle.SelectionBackColor = Color.FromArgb(219, 238, 237);
            DefaultCellStyle.SelectionForeColor = UiTheme.InkPrimary;
            DefaultCellStyle.WrapMode = DataGridViewTriState.False;

            AlternatingRowsDefaultCellStyle.BackColor = UiTheme.RowAltBg;
            AlternatingRowsDefaultCellStyle.ForeColor = UiTheme.InkPrimary;
            AlternatingRowsDefaultCellStyle.SelectionBackColor = Color.FromArgb(219, 238, 237);
            AlternatingRowsDefaultCellStyle.SelectionForeColor = UiTheme.InkPrimary;
        }
    }

    public static class AsanSymbolHelper
    {
        /// <summary>
        /// Draws a self-authored GDI+ printer migration vector emblem (zero external/copyrighted logos).
        /// </summary>
        public static Bitmap CreateHeaderBitmap(int size)
        {
            Bitmap bmp = new Bitmap(size, size);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);

                using (SolidBrush badgeBg = new SolidBrush(UiTheme.AsanGreen))
                using (Pen badgeBorder = new Pen(UiTheme.HeaderUtilBorder, 1.5f))
                {
                    g.FillEllipse(badgeBg, 1, 1, size - 3, size - 3);
                    g.DrawEllipse(badgeBorder, 1, 1, size - 3, size - 3);
                }

                float s = size / 40f;
                using (SolidBrush whiteBrush = new SolidBrush(Color.White))
                using (SolidBrush orangeBrush = new SolidBrush(UiTheme.AsanOrangeLine))
                using (Pen tealPen = new Pen(UiTheme.AsanDeep, 1.4f * s))
                {
                    // Paper tray top
                    g.FillRectangle(whiteBrush, 12f * s, 8f * s, 16f * s, 6f * s);
                    // Printer body
                    g.FillRectangle(whiteBrush, 8f * s, 14f * s, 24f * s, 12f * s);
                    // Output sheet
                    g.FillRectangle(whiteBrush, 12f * s, 24f * s, 16f * s, 8f * s);
                    g.DrawLine(tealPen, 15f * s, 27f * s, 25f * s, 27f * s);
                    g.DrawLine(tealPen, 15f * s, 29.5f * s, 22f * s, 29.5f * s);
                    // Orange status dot
                    g.FillEllipse(orangeBrush, 26f * s, 16.5f * s, 4f * s, 4f * s);
                }
            }
            return bmp;
        }

        public static Icon CreateAppIcon()
        {
            using (Bitmap bmp = CreateHeaderBitmap(32))
            {
                IntPtr hIcon = bmp.GetHicon();
                try
                {
                    Icon raw = Icon.FromHandle(hIcon);
                    return (Icon)raw.Clone();
                }
                finally
                {
                    DestroyIconNative(hIcon);
                }
            }
        }

        [System.Runtime.InteropServices.DllImport("user32.dll", SetLastError = true)]
        private static extern bool DestroyIcon(IntPtr hIcon);

        private static void DestroyIconNative(IntPtr hIcon)
        {
            if (hIcon != IntPtr.Zero)
            {
                DestroyIcon(hIcon);
            }
        }
    }

    public static class SideWindowPositioner
    {
        public static void PlaceBesideOwner(Form child, Form owner)
        {
            if (child == null)
            {
                return;
            }
            if (owner == null || owner.WindowState == FormWindowState.Minimized)
            {
                child.StartPosition = FormStartPosition.CenterScreen;
                return;
            }

            Rectangle work = Screen.FromControl(owner).WorkingArea;
            child.StartPosition = FormStartPosition.Manual;

            int desiredX = owner.Right + 10;
            if (desiredX + child.Width > work.Right)
            {
                desiredX = owner.Left - child.Width - 10;
            }
            if (desiredX < work.Left)
            {
                desiredX = Math.Max(work.Left, work.Right - child.Width);
            }

            int desiredY = owner.Top;
            if (desiredY + child.Height > work.Bottom)
            {
                desiredY = Math.Max(work.Top, work.Bottom - child.Height);
            }
            if (desiredY < work.Top)
            {
                desiredY = work.Top;
            }

            child.Location = new Point(desiredX, desiredY);
        }
    }
}
