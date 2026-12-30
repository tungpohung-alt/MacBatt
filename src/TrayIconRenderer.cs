using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace MacBatt
{
    /// <summary>
    /// 動態繪製 Windows 右下角系統匣高清晰度 macOS 風格圖示（三種風格可即時切換）：
    ///   - Ring       : Apple Watch 圓環 + 大粗體數字（無進度線切字問題）
    ///   - MinimalBar : 超大純白數字 + 底部發光狀態條
    ///   - Capsule    : iOS 風格滿版柔和電池膠囊（均勻色底，不從中間切字）
    /// </summary>
    public static class TrayIconRenderer
    {
        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool DestroyIcon(IntPtr hIcon);

        public static Color GetAccentColor(BatterySnapshot snap)
        {
            if (snap == null) return Color.FromArgb(142, 142, 147);
            if (snap.IsForceDischarging) return Color.FromArgb(10, 132, 255);  // Apple Blue
            if (snap.IsMaintaining)      return Color.FromArgb(191, 90, 242);  // Apple Purple
            if (snap.IsHeatPaused || (snap.IsPaused && snap.AcConnected) || (snap.Percent <= 15 && !snap.AcConnected))
                return Color.FromArgb(255, 69, 58);                            // Apple Red
            if (snap.IsCharging)         return Color.FromArgb(255, 159, 10);  // Apple Amber
            if (snap.AcConnected)        return Color.FromArgb(48, 209, 88);   // Apple Green
            return Color.FromArgb(10, 132, 255);                               // Apple Blue
        }

        public static Icon CreateIcon(BatterySnapshot snap, TrayIconStyle style)
        {
            int pct = snap != null ? Math.Max(0, Math.Min(100, snap.Percent)) : 0;
            Color accent = GetAccentColor(snap);

            using (Bitmap bmp = RenderBitmap(pct, accent, style, 32))
            {
                IntPtr hIcon = bmp.GetHicon();
                Icon temp = Icon.FromHandle(hIcon);
                Icon copy = (Icon)temp.Clone();
                DestroyIcon(hIcon);
                return copy;
            }
        }

        public static Bitmap RenderBitmap(int pct, Color accent, TrayIconStyle style, int size)
        {
            Bitmap bmp = new Bitmap(size, size);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                g.Clear(Color.Transparent);

                float s = size / 32.0f;
                string txt = pct >= 100 ? "F" : pct.ToString();

                if (style == TrayIconStyle.Ring)
                {
                    // 深色圓底 + 外環電量弧度 + 中間超大數字
                    using (SolidBrush bg = new SolidBrush(Color.FromArgb(235, 22, 22, 24)))
                    {
                        g.FillEllipse(bg, 1 * s, 1 * s, 30 * s, 30 * s);
                    }
                    RectangleF ringRect = new RectangleF(2.5f * s, 2.5f * s, 27 * s, 27 * s);
                    using (Pen track = new Pen(Color.FromArgb(72, 255, 255, 255), 3.0f * s))
                    {
                        g.DrawArc(track, ringRect, 0, 360);
                    }
                    float sweep = (float)(360.0 * (pct / 100.0));
                    if (sweep > 1)
                    {
                        using (Pen prog = new Pen(accent, 3.2f * s))
                        {
                            prog.StartCap = LineCap.Round;
                            prog.EndCap = LineCap.Round;
                            g.DrawArc(prog, ringRect, -90, sweep);
                        }
                    }
                    float fontSize = (txt.Length >= 2 ? 12.2f : 14.0f) * s;
                    using (Font f = new Font("Segoe UI", fontSize, FontStyle.Bold, GraphicsUnit.Pixel))
                    using (StringFormat sf = CenterFormat())
                    using (SolidBrush fg = new SolidBrush(Color.White))
                    {
                        g.DrawString(txt, f, fg, new RectangleF(0, 0.5f * s, size, size), sf);
                    }
                }
                else if (style == TrayIconStyle.MinimalBar)
                {
                    // 極簡超大純白數字 + 底部圓角發光狀態條
                    float fontSize = (txt.Length >= 2 ? 18.5f : 20.0f) * s;
                    using (Font f = new Font("Segoe UI", fontSize, FontStyle.Bold, GraphicsUnit.Pixel))
                    using (StringFormat sf = CenterFormat())
                    using (SolidBrush sh = new SolidBrush(Color.FromArgb(180, 0, 0, 0)))
                    using (SolidBrush fg = new SolidBrush(Color.White))
                    {
                        RectangleF tr = new RectangleF(0, 0.0f * s, size, 24.5f * s);
                        g.DrawString(txt, f, sh, new RectangleF(tr.X + 0.8f * s, tr.Y + 0.8f * s, tr.Width, tr.Height), sf);
                        g.DrawString(txt, f, fg, tr, sf);
                    }
                    RectangleF trackR = new RectangleF(2 * s, 25.5f * s, 28 * s, 4.5f * s);
                    using (GraphicsPath tp = RoundedRect(trackR, 2.2f * s))
                    using (SolidBrush tb = new SolidBrush(Color.FromArgb(80, 255, 255, 255)))
                    {
                        g.FillPath(tb, tp);
                    }
                    float fw = Math.Max(4.5f * s, 28 * s * (pct / 100.0f));
                    RectangleF fillR = new RectangleF(2 * s, 25.5f * s, fw, 4.5f * s);
                    using (GraphicsPath fp = RoundedRect(fillR, 2.2f * s))
                    using (SolidBrush fb = new SolidBrush(accent))
                    {
                        g.FillPath(fb, fp);
                    }
                }
                else
                {
                    // Capsule: 滿版柔和均勻色底電池膠囊（數字完全不被進度線切開）
                    RectangleF body = new RectangleF(1.0f * s, 4.5f * s, 27.5f * s, 23.0f * s);
                    using (GraphicsPath path = RoundedRect(body, 6.0f * s))
                    {
                        using (SolidBrush fill = new SolidBrush(Color.FromArgb(205, accent.R, accent.G, accent.B)))
                        {
                            g.FillPath(fill, path);
                        }
                        using (Pen border = new Pen(Color.FromArgb(220, 255, 255, 255), 1.4f * s))
                        {
                            g.DrawPath(border, path);
                        }
                    }
                    // 正極圓頭
                    RectangleF cap = new RectangleF(29.3f * s, 12.0f * s, 2.2f * s, 8.0f * s);
                    using (GraphicsPath cp = RoundedRect(cap, 1.0f * s))
                    using (SolidBrush cb = new SolidBrush(Color.FromArgb(215, 255, 255, 255)))
                    {
                        g.FillPath(cb, cp);
                    }

                    float fontSize = (txt.Length >= 2 ? 14.0f : 15.5f) * s;
                    using (Font f = new Font("Segoe UI", fontSize, FontStyle.Bold, GraphicsUnit.Pixel))
                    using (StringFormat sf = CenterFormat())
                    using (SolidBrush sh = new SolidBrush(Color.FromArgb(140, 0, 0, 0)))
                    using (SolidBrush fg = new SolidBrush(Color.White))
                    {
                        RectangleF tr = new RectangleF(body.X, body.Y + 0.5f * s, body.Width, body.Height);
                        g.DrawString(txt, f, sh, new RectangleF(tr.X + 0.7f * s, tr.Y + 0.7f * s, tr.Width, tr.Height), sf);
                        g.DrawString(txt, f, fg, tr, sf);
                    }
                }
            }
            return bmp;
        }

        public static void RenderPreviewStrip(string outPath)
        {
            int w = 660;
            int h = 190;
            using (Bitmap canvas = new Bitmap(w, h))
            using (Graphics g = Graphics.FromImage(canvas))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                g.Clear(Color.FromArgb(255, 13, 17, 23));

                string[] names = new string[] { "Style A: 圓環 / Ring", "Style B: 光條 / Minimal", "Style C: 膠囊 / Capsule" };
                TrayIconStyle[] styles = new TrayIconStyle[] { TrayIconStyle.Ring, TrayIconStyle.MinimalBar, TrayIconStyle.Capsule };
                Color[] stateColors = new Color[] {
                    Color.FromArgb(255, 159, 10), // 充電中 Amber
                    Color.FromArgb(48, 209, 88),  // 已達上限 Green
                    Color.FromArgb(10, 132, 255)  // 電池放電 Blue
                };
                int[] pcts = new int[] { 58, 60, 82 };

                using (Font fTitle = new Font("Microsoft JhengHei UI", 13.5f, FontStyle.Bold, GraphicsUnit.Pixel))
                using (SolidBrush brText = new SolidBrush(Color.FromArgb(255, 240, 240, 245)))
                using (SolidBrush brCard = new SolidBrush(Color.FromArgb(255, 28, 28, 32)))
                using (Pen penCard = new Pen(Color.FromArgb(40, 255, 255, 255), 1))
                using (StringFormat sf = CenterFormat())
                {
                    for (int i = 0; i < 3; i++)
                    {
                        float cx = 18 + i * 212;
                        RectangleF cr = new RectangleF(cx, 18, 198, 154);
                        using (GraphicsPath cp = RoundedRect(cr, 14))
                        {
                            g.FillPath(brCard, cp);
                            g.DrawPath(penCard, cp);
                        }
                        using (Bitmap iconBmp = RenderBitmap(pcts[i], stateColors[i], styles[i], 72))
                        {
                            g.DrawImage(iconBmp, cx + 63, 40, 72, 72);
                        }
                        g.DrawString(names[i], fTitle, brText, new RectangleF(cx + 4, 128, 190, 26), sf);
                    }
                }
                canvas.Save(outPath, ImageFormat.Png);
            }
        }

        private static StringFormat CenterFormat()
        {
            StringFormat sf = new StringFormat();
            sf.Alignment = StringAlignment.Center;
            sf.LineAlignment = StringAlignment.Center;
            return sf;
        }

        private static GraphicsPath RoundedRect(RectangleF r, float radius)
        {
            float d = radius * 2;
            GraphicsPath path = new GraphicsPath();
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }
}
