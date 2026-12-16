using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace RimeIceUpdater
{
    public class SkinFxConfig
    {
        public bool fx_enabled { get; set; }
        public bool dragon_enabled { get; set; }
        public int backdrop_opacity { get; set; }

        public static SkinFxConfig CreateDefault()
        {
            return new SkinFxConfig
            {
                fx_enabled = true,
                dragon_enabled = true,
                backdrop_opacity = 232
            };
        }
    }

    public static class SkinFxAssets
    {
        private static readonly object _lock = new object();
        private static readonly Dictionary<string, Bitmap> _cache = new Dictionary<string, Bitmap>(StringComparer.OrdinalIgnoreCase);

        private static Bitmap LoadEmbedded(string resourceName)
        {
            lock (_lock)
            {
                Bitmap cached;
                if (_cache.TryGetValue(resourceName, out cached))
                    return cached;

                try
                {
                    var asm = Assembly.GetExecutingAssembly();
                    using (var stream = asm.GetManifestResourceStream(resourceName))
                    {
                        if (stream != null)
                        {
                            using (var tmp = new Bitmap(stream))
                            {
                                var copy = new Bitmap(tmp.Width, tmp.Height, PixelFormat.Format32bppPArgb);
                                using (var g = Graphics.FromImage(copy))
                                {
                                    g.DrawImage(tmp, 0, 0, tmp.Width, tmp.Height);
                                }
                                _cache[resourceName] = copy;
                                return copy;
                            }
                        }
                    }
                }
                catch { }

                _cache[resourceName] = null;
                return null;
            }
        }

        public static Bitmap GetBackdrop(string skinId)
        {
            if (string.IsNullOrEmpty(skinId)) return null;
            return LoadEmbedded("bg_" + skinId + ".jpg");
        }

        public static Bitmap GetDragon()
        {
            return LoadEmbedded("dragon_top.png");
        }
    }

    public static class SkinFxRenderer
    {
        private static readonly string[] MatrixGlyphs = new[] { "0", "1", "アイ", "Ξ", "◈", "7", "9", "λ", "∑", "Ω", "4", "1", "0", "⌘" };

        public static GraphicsPath CreateRoundedRectPath(Rectangle bounds, int radius)
        {
            var path = new GraphicsPath();
            if (radius <= 0)
            {
                path.AddRectangle(bounds);
                return path;
            }
            int d = Math.Min(radius * 2, Math.Min(bounds.Width, bounds.Height));
            if (d <= 0)
            {
                path.AddRectangle(bounds);
                return path;
            }
            path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
            path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
            path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
            path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        /// <summary>
        /// Renders the skin's bespoke AI artwork backdrop with live procedural dynamic effects
        /// clipped cleanly to a rounded rectangle.
        /// </summary>
        public static void DrawDynamicBackdrop(Graphics g, Rectangle rect, int radius, string skinId, double t, int opacity)
        {
            if (rect.Width <= 4 || rect.Height <= 4) return;
            var state = g.Save();
            try
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;

                using (var clipPath = CreateRoundedRectPath(rect, radius))
                {
                    g.SetClip(clipPath, CombineMode.Intersect);

                    // 1. Base AI artwork with gentle cinematic Ken Burns parallax & breathing zoom
                    var bg = SkinFxAssets.GetBackdrop(skinId);
                    if (bg != null)
                    {
                        float zoom = 1.07f + 0.03f * (float)Math.Sin(t * 0.65);
                        float panX = (float)Math.Sin(t * 0.42) * 0.028f;
                        float panY = (float)Math.Cos(t * 0.55) * 0.025f;

                        // Cover-fit calculation
                        float scaleX = (float)rect.Width / bg.Width;
                        float scaleY = (float)rect.Height / bg.Height;
                        float scale = Math.Max(scaleX, scaleY) * zoom;

                        float drawW = bg.Width * scale;
                        float drawH = bg.Height * scale;
                        float drawX = rect.X + (rect.Width - drawW) * 0.5f + panX * rect.Width;
                        float drawY = rect.Y + (rect.Height - drawH) * 0.5f + panY * rect.Height;

                        float alphaFrac = Math.Max(0.25f, Math.Min(1.0f, opacity / 255f));
                        using (var ia = new ImageAttributes())
                        {
                            var cm = new ColorMatrix();
                            cm.Matrix33 = alphaFrac;
                            ia.SetColorMatrix(cm, ColorMatrixFlag.Default, ColorAdjustType.Bitmap);
                            g.DrawImage(
                                bg,
                                new Rectangle((int)drawX, (int)drawY, (int)Math.Ceiling(drawW), (int)Math.Ceiling(drawH)),
                                0, 0, bg.Width, bg.Height,
                                GraphicsUnit.Pixel,
                                ia);
                        }
                    }

                    // 2. Theme-specific procedural live animation layer
                    switch ((skinId ?? "").ToLowerInvariant())
                    {
                        case "quantum_holo":
                            DrawQuantumFx(g, rect, t);
                            break;
                        case "cyber_overdrive":
                            DrawCyberFx(g, rect, t);
                            break;
                        case "matrix_core":
                            DrawMatrixFx(g, rect, t);
                            break;
                        case "mecha_core":
                            DrawMechaFx(g, rect, t);
                            break;
                        case "redline_hud":
                            DrawRedlineFx(g, rect, t);
                            break;
                        case "qinglv_liuli":
                            DrawJadeMistFx(g, rect, t);
                            break;
                        default:
                            DrawQuantumFx(g, rect, t);
                            break;
                    }

                    // 3. Subtle readability veil so candidate text stays ultra-crisp
                    Color veilColor = string.Equals(skinId, "qinglv_liuli", StringComparison.OrdinalIgnoreCase)
                        ? Color.FromArgb(46, 12, 42, 52)
                        : Color.FromArgb(62, 6, 8, 12);
                    using (var veil = new SolidBrush(veilColor))
                    {
                        g.FillRectangle(veil, rect);
                    }
                }
            }
            finally
            {
                g.Restore(state);
            }
        }

        private static void DrawQuantumFx(Graphics g, Rectangle r, double t)
        {
            // Sweeping cyan holographic scan beam
            float sweepPos = (float)((t * 0.28) % 1.4) - 0.2f;
            float beamX = r.X + sweepPos * r.Width;
            var beamRect = new RectangleF(beamX - 42, r.Y, 84, r.Height);
            using (var br = new LinearGradientBrush(beamRect, Color.Transparent, Color.Transparent, 0f))
            {
                var cb = new ColorBlend
                {
                    Colors = new[] { Color.FromArgb(0, 0, 240, 255), Color.FromArgb(55, 0, 240, 255), Color.FromArgb(0, 0, 240, 255) },
                    Positions = new[] { 0f, 0.5f, 1f }
                };
                br.InterpolationColors = cb;
                g.FillRectangle(br, beamRect);
            }

            // Rotating quantum energy arcs in right corner
            float cx = r.Right - 36f;
            float cy = r.Y + r.Height * 0.5f;
            float angle1 = (float)(t * 45.0 % 360.0);
            float angle2 = (float)((-t * 68.0) % 360.0);
            using (var pen1 = new Pen(Color.FromArgb(95, 0, 240, 255), 1.6f))
            using (var pen2 = new Pen(Color.FromArgb(70, 120, 255, 255), 1.2f))
            {
                g.DrawArc(pen1, cx - 28, cy - 28, 56, 56, angle1, 110);
                g.DrawArc(pen2, cx - 20, cy - 20, 40, 40, angle2, 140);
            }

            // Drifting cyan starlight particles
            for (int i = 0; i < 16; i++)
            {
                double seed = i * 1.73 + 0.4;
                float px = r.X + (float)(((seed * 97.3 + t * (16 + (i % 5) * 6)) % r.Width));
                float py = r.Y + (float)((Math.Sin(t * 1.4 + seed * 3.1) * 0.42 + 0.5) * r.Height);
                int alpha = (int)(90 + 110 * Math.Abs(Math.Sin(t * 2.2 + seed)));
                float sz = 1.6f + (i % 3) * 0.8f;
                using (var b = new SolidBrush(Color.FromArgb(alpha, 120, 248, 255)))
                {
                    g.FillEllipse(b, px, py, sz, sz);
                }
            }
        }

        private static void DrawCyberFx(Graphics g, Rectangle r, double t)
        {
            // Diagonal neon rain streaks
            using (var rainMagenta = new Pen(Color.FromArgb(65, 255, 42, 133), 1.1f))
            using (var rainCyan = new Pen(Color.FromArgb(60, 0, 234, 255), 1.0f))
            {
                for (int i = 0; i < 20; i++)
                {
                    double phase = ((t * (1.2 + (i % 4) * 0.35) + i * 0.23) % 1.2) - 0.1;
                    float x0 = r.X + ((i * 53 + 17) % Math.Max(1, r.Width));
                    float y0 = r.Y + (float)(phase * r.Height);
                    g.DrawLine((i % 2 == 0) ? rainMagenta : rainCyan, x0, y0, x0 - 8, y0 + 16);
                }
            }

            // Electric neon light sweep across top/bottom edge
            float pulse = (float)(0.5 + 0.5 * Math.Sin(t * 3.2));
            var topGlow = new Rectangle(r.X, r.Y, r.Width, Math.Max(4, r.Height / 4));
            using (var lg = new LinearGradientBrush(topGlow, Color.FromArgb((int)(42 + 34 * pulse), 255, 42, 133), Color.Transparent, 90f))
            {
                g.FillRectangle(lg, topGlow);
            }
            var botGlow = new Rectangle(r.X, r.Bottom - Math.Max(4, r.Height / 4), r.Width, Math.Max(4, r.Height / 4));
            using (var lg = new LinearGradientBrush(botGlow, Color.Transparent, Color.FromArgb((int)(38 + 30 * (1f - pulse)), 0, 234, 255), 90f))
            {
                g.FillRectangle(lg, botGlow);
            }
        }

        private static void DrawMatrixFx(Graphics g, Rectangle r, double t)
        {
            // Cascading emerald matrix glyph rain
            using (var fnt = new Font("Consolas", 8.5f, FontStyle.Bold))
            {
                int cols = Math.Max(8, r.Width / 24);
                for (int c = 0; c < cols; c++)
                {
                    float cx = r.X + c * 24 + 6;
                    double speed = 0.55 + (c % 5) * 0.18;
                    double headNorm = ((t * speed + c * 0.37) % 1.5) - 0.25;
                    float headY = r.Y + (float)(headNorm * r.Height);

                    for (int k = 0; k < 4; k++)
                    {
                        float gy = headY - k * 12;
                        if (gy < r.Y - 12 || gy > r.Bottom) continue;
                        int a = (k == 0) ? 165 : Math.Max(20, 110 - k * 28);
                        Color col = (k == 0) ? Color.FromArgb(a, 190, 255, 215) : Color.FromArgb(a, 0, 255, 136);
                        string glyph = MatrixGlyphs[(c * 3 + k + (int)(t * 4)) % MatrixGlyphs.Length];
                        using (var br = new SolidBrush(col))
                        {
                            g.DrawString(glyph, fnt, br, cx, gy);
                        }
                    }
                }
            }

            // Horizontal circuit scanline
            float scanY = r.Y + (float)(((t * 0.45) % 1.0) * r.Height);
            using (var pen = new Pen(Color.FromArgb(75, 0, 255, 136), 1.5f))
            {
                g.DrawLine(pen, r.X, scanY, r.Right, scanY);
            }
        }

        private static void DrawMechaFx(Graphics g, Rectangle r, double t)
        {
            // Pulsing molten-gold furnace glow from bottom
            float pulse = (float)(0.5 + 0.5 * Math.Sin(t * 2.4));
            int glowH = Math.Max(10, r.Height / 2);
            var botRect = new Rectangle(r.X, r.Bottom - glowH, r.Width, glowH);
            using (var lg = new LinearGradientBrush(botRect, Color.Transparent, Color.FromArgb((int)(40 + 42 * pulse), 255, 140, 20), 90f))
            {
                g.FillRectangle(lg, botRect);
            }

            // Diagonal golden molten energy sweep
            float sweep = (float)(((t * 0.24) % 1.6) - 0.3);
            float sx = r.X + sweep * r.Width;
            var sRect = new RectangleF(sx - 35, r.Y, 70, r.Height);
            using (var br = new LinearGradientBrush(sRect, Color.Transparent, Color.Transparent, 25f))
            {
                br.InterpolationColors = new ColorBlend
                {
                    Colors = new[] { Color.FromArgb(0, 255, 175, 40), Color.FromArgb(48, 255, 185, 50), Color.FromArgb(0, 255, 175, 40) },
                    Positions = new[] { 0f, 0.5f, 1f }
                };
                g.FillRectangle(br, sRect);
            }

            // Rising fiery embers
            for (int i = 0; i < 20; i++)
            {
                double seed = i * 2.17 + 0.9;
                double life = (t * (0.38 + (i % 4) * 0.14) + seed) % 1.0;
                float ex = r.X + (float)(((i * 37 + 19) % Math.Max(1, r.Width)) + Math.Sin(t * 2.5 + seed) * 10.0);
                float ey = r.Bottom - (float)(life * r.Height * 1.05);
                int alpha = (int)(Math.Sin(life * Math.PI) * 210);
                if (alpha <= 5) continue;
                float sz = 1.8f + (i % 3) * 0.9f;
                using (var br = new SolidBrush(Color.FromArgb(alpha, 255, (byte)(155 + (i % 3) * 35), 36)))
                {
                    g.FillEllipse(br, ex, ey, sz, sz);
                }
            }
        }

        private static void DrawRedlineFx(Graphics g, Rectangle r, double t)
        {
            // High-speed crimson warp streaks
            for (int i = 0; i < 14; i++)
            {
                double prog = (t * (0.9 + (i % 4) * 0.32) + i * 0.29) % 1.3 - 0.15;
                float y = r.Y + ((i * 23 + 9) % Math.Max(1, r.Height));
                float x = r.X + (float)(prog * r.Width);
                float len = 26 + (i % 4) * 14;
                using (var pen = new Pen(Color.FromArgb(95, 255, 56, 86), 1.3f))
                {
                    g.DrawLine(pen, x, y, x + len, y);
                }
            }

            // Sweeping tactical radar line
            float rx = r.X + (float)(((t * 0.36) % 1.2 - 0.1) * r.Width);
            var radarRect = new RectangleF(rx - 30, r.Y, 34, r.Height);
            using (var lg = new LinearGradientBrush(radarRect, Color.FromArgb(0, 255, 46, 76), Color.FromArgb(80, 255, 46, 76), 0f))
            {
                g.FillRectangle(lg, radarRect);
            }
            using (var pen = new Pen(Color.FromArgb(145, 255, 92, 112), 1.5f))
            {
                g.DrawLine(pen, rx + 3, r.Y, rx + 3, r.Bottom);
            }
        }

        private static void DrawJadeMistFx(Graphics g, Rectangle r, double t)
        {
            // Flowing ethereal cloud mist ribbons
            for (int m = 0; m < 3; m++)
            {
                float mx = r.X + (float)(((t * (14 + m * 6) + m * 140) % (r.Width + 160)) - 120);
                float my = r.Y + r.Height * (0.28f + m * 0.24f) + (float)Math.Sin(t * 0.9 + m) * 5f;
                var mistRect = new RectangleF(mx, my, 150, 26);
                using (var path = new GraphicsPath())
                {
                    path.AddEllipse(mistRect);
                    using (var pgb = new PathGradientBrush(path))
                    {
                        pgb.CenterColor = Color.FromArgb(46, 210, 248, 244);
                        pgb.SurroundColors = new[] { Color.FromArgb(0, 180, 235, 230) };
                        g.FillPath(pgb, path);
                    }
                }
            }

            // Floating golden-jade fireflies
            for (int i = 0; i < 14; i++)
            {
                double seed = i * 1.91 + 0.5;
                float fx = r.X + (float)(((i * 49 + 20 + t * (9 + (i % 3) * 4)) % Math.Max(1, r.Width)));
                float fy = r.Y + (float)((0.5 + 0.4 * Math.Sin(t * 1.1 + seed * 2.3)) * r.Height);
                int alpha = (int)(75 + 135 * Math.Abs(Math.Sin(t * 1.8 + seed)));
                float sz = 2.0f + (i % 3) * 0.8f;
                using (var br = new SolidBrush(Color.FromArgb(alpha, 235, 255, 210)))
                {
                    g.FillEllipse(br, fx, fy, sz, sz);
                }
            }
        }

        /// <summary>
        /// Draws a flowing animated multi-stop gradient border tailored to each skin.
        /// </summary>
        public static void DrawGradientBorder(Graphics g, Rectangle rect, int radius, string skinId, double t, float strokeWidth = 2.2f)
        {
            if (rect.Width <= 4 || rect.Height <= 4) return;
            var state = g.Save();
            try
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                Color[] palette;
                switch ((skinId ?? "").ToLowerInvariant())
                {
                    case "quantum_holo":
                        palette = new[]
                        {
                            Color.FromArgb(255, 0, 240, 255),
                            Color.FromArgb(255, 46, 123, 255),
                            Color.FromArgb(255, 168, 85, 247),
                            Color.FromArgb(255, 0, 240, 255)
                        };
                        break;
                    case "cyber_overdrive":
                        palette = new[]
                        {
                            Color.FromArgb(255, 255, 42, 133),
                            Color.FromArgb(255, 168, 50, 255),
                            Color.FromArgb(255, 0, 234, 255),
                            Color.FromArgb(255, 255, 42, 133)
                        };
                        break;
                    case "matrix_core":
                        palette = new[]
                        {
                            Color.FromArgb(255, 0, 255, 136),
                            Color.FromArgb(255, 0, 229, 195),
                            Color.FromArgb(255, 155, 255, 0),
                            Color.FromArgb(255, 0, 255, 136)
                        };
                        break;
                    case "mecha_core":
                        palette = new[]
                        {
                            Color.FromArgb(255, 255, 215, 94),
                            Color.FromArgb(255, 255, 140, 26),
                            Color.FromArgb(255, 232, 59, 24),
                            Color.FromArgb(255, 255, 215, 94)
                        };
                        break;
                    case "redline_hud":
                        palette = new[]
                        {
                            Color.FromArgb(255, 255, 46, 76),
                            Color.FromArgb(255, 255, 106, 43),
                            Color.FromArgb(255, 217, 43, 255),
                            Color.FromArgb(255, 255, 46, 76)
                        };
                        break;
                    case "qinglv_liuli":
                        palette = new[]
                        {
                            Color.FromArgb(255, 124, 240, 230),
                            Color.FromArgb(255, 50, 155, 176),
                            Color.FromArgb(255, 232, 212, 152),
                            Color.FromArgb(255, 124, 240, 230)
                        };
                        break;
                    default:
                        palette = new[]
                        {
                            Color.FromArgb(255, 0, 240, 255),
                            Color.FromArgb(255, 168, 85, 247),
                            Color.FromArgb(255, 0, 240, 255)
                        };
                        break;
                }

                float angle = (float)((t * 52.0) % 360.0);
                var brushRect = new Rectangle(rect.X - 2, rect.Y - 2, rect.Width + 4, rect.Height + 4);
                var innerRect = new Rectangle(rect.X + 1, rect.Y + 1, Math.Max(2, rect.Width - 2), Math.Max(2, rect.Height - 2));

                using (var path = CreateRoundedRectPath(innerRect, Math.Max(1, radius)))
                using (var lg = new LinearGradientBrush(brushRect, palette[0], palette[palette.Length - 1], angle))
                {
                    var cb = new ColorBlend
                    {
                        Colors = palette,
                        Positions = palette.Length == 4
                            ? new[] { 0f, 0.34f, 0.68f, 1f }
                            : new[] { 0f, 0.5f, 1f }
                    };
                    lg.InterpolationColors = cb;

                    // Soft outer neon rim bloom (translucent)
                    var glowColors = new Color[palette.Length];
                    for (int i = 0; i < palette.Length; i++)
                        glowColors[i] = Color.FromArgb(78, palette[i]);
                    using (var lgGlow = new LinearGradientBrush(brushRect, glowColors[0], glowColors[glowColors.Length - 1], angle))
                    {
                        lgGlow.InterpolationColors = new ColorBlend
                        {
                            Colors = glowColors,
                            Positions = cb.Positions
                        };
                        using (var glowPen = new Pen(lgGlow, strokeWidth + 3.2f))
                        {
                            glowPen.LineJoin = LineJoin.Round;
                            g.DrawPath(glowPen, path);
                        }
                    }
                    // Crisp core gradient stroke
                    using (var corePen = new Pen(lg, strokeWidth))
                    {
                        corePen.LineJoin = LineJoin.Round;
                        g.DrawPath(corePen, path);
                    }
                }
            }
            finally
            {
                g.Restore(state);
            }
        }

        /// <summary>
        /// Computes the recommended top-dragon rectangle relative to the candidate box rectangle.
        /// Places the golden dragon directly along the top border (matching the user's red-box area).
        /// </summary>
        public static Rectangle ComputeDragonBounds(Rectangle candidateRect)
        {
            var dragon = SkinFxAssets.GetDragon();
            float aspect = (dragon != null && dragon.Height > 0) ? ((float)dragon.Width / dragon.Height) : 1.98f;
            int dw = (int)Math.Max(180, Math.Min(candidateRect.Width * 0.72f, 310f));
            int dh = (int)Math.Round(dw / aspect);
            int dx = candidateRect.X + (candidateRect.Width - dw) / 2;
            // Claws grip the top edge of the candidate box (~20% overlap onto top border, rest rises above)
            int dy = candidateRect.Y - (int)(dh * 0.78f);
            return new Rectangle(dx, dy, dw, dh);
        }

        /// <summary>
        /// Draws the majestic black-gold molten dragon perched above candidateRect with live breathing,
        /// golden aura, and rising fiery ember sparks.
        /// </summary>
        public static void DrawTopDragon(Graphics g, Rectangle dragonRect, double t)
        {
            var dragon = SkinFxAssets.GetDragon();
            if (dragon == null || dragonRect.Width <= 8 || dragonRect.Height <= 8) return;

            var state = g.Save();
            try
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;

                // Gentle breathing hover motion
                float bobY = (float)(Math.Sin(t * 2.1) * 2.2);
                float pulse = (float)(0.5 + 0.5 * Math.Sin(t * 2.8));

                // 1. Subtle golden fire aura behind head & flame tail
                var headGlow = new RectangleF(dragonRect.X + dragonRect.Width * 0.62f, dragonRect.Y + dragonRect.Height * 0.08f + bobY, dragonRect.Width * 0.34f, dragonRect.Height * 0.55f);
                using (var gp = new GraphicsPath())
                {
                    gp.AddEllipse(headGlow);
                    using (var pgb = new PathGradientBrush(gp))
                    {
                        pgb.CenterColor = Color.FromArgb((int)(55 + 45 * pulse), 255, 165, 30);
                        pgb.SurroundColors = new[] { Color.FromArgb(0, 255, 120, 10) };
                        g.FillPath(pgb, gp);
                    }
                }
                var tailGlow = new RectangleF(dragonRect.X - dragonRect.Width * 0.02f, dragonRect.Y + dragonRect.Height * 0.22f + bobY, dragonRect.Width * 0.26f, dragonRect.Height * 0.45f);
                using (var gp = new GraphicsPath())
                {
                    gp.AddEllipse(tailGlow);
                    using (var pgb = new PathGradientBrush(gp))
                    {
                        pgb.CenterColor = Color.FromArgb((int)(50 + 40 * (1f - pulse)), 255, 140, 20);
                        pgb.SurroundColors = new[] { Color.FromArgb(0, 255, 100, 0) };
                        g.FillPath(pgb, gp);
                    }
                }

                // 2. Draw crisp transparent mechanical golden dragon
                var dest = new RectangleF(dragonRect.X, dragonRect.Y + bobY, dragonRect.Width, dragonRect.Height);
                g.DrawImage(dragon, dest);

                // 3. Rising golden ember sparks floating off the dragon's mane & tail
                for (int i = 0; i < 12; i++)
                {
                    double seed = i * 1.83 + 0.3;
                    double life = (t * (0.55 + (i % 3) * 0.18) + seed) % 1.0;
                    float sx = dragonRect.X + dragonRect.Width * (0.08f + 0.84f * ((i * 29 % 100) / 100f)) + (float)Math.Sin(t * 3.0 + seed) * 5f;
                    float sy = dragonRect.Y + dragonRect.Height * 0.65f - (float)(life * dragonRect.Height * 0.72f) + bobY;
                    int a = (int)(Math.Sin(life * Math.PI) * 225);
                    if (a <= 5) continue;
                    float sz = 1.6f + (i % 3) * 0.8f;
                    using (var br = new SolidBrush(Color.FromArgb(a, 255, (byte)(175 + (i % 3) * 25), 48)))
                    {
                        g.FillEllipse(br, sx, sy, sz, sz);
                    }
                }
            }
            finally
            {
                g.Restore(state);
            }
        }
    }

    /// <summary>
    /// Click-through, focus-free per-pixel-alpha layered window (UpdateLayeredWindow).
    /// </summary>
    public class LayeredOverlayWindow : NativeWindow, IDisposable
    {
        private const int WS_POPUP = unchecked((int)0x80000000);
        private const int WS_EX_LAYERED = 0x00080000;
        private const int WS_EX_TRANSPARENT = 0x00000020;
        private const int WS_EX_TOOLWINDOW = 0x00000080;
        private const int WS_EX_NOACTIVATE = 0x08000000;
        private const int WS_EX_TOPMOST = 0x00000008;
        private const int SW_HIDE = 0;
        private const int SW_SHOWNOACTIVATE = 4;
        private const int ULW_ALPHA = 0x02;
        private const byte AC_SRC_OVER = 0x00;
        private const byte AC_SRC_ALPHA = 0x01;
        private const uint SWP_NOACTIVATE = 0x0010;
        private const uint SWP_NOOWNERZORDER = 0x0200;
        private const uint SWP_NOSIZE = 0x0001;
        private const uint SWP_NOMOVE = 0x0002;
        public static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT { public int x, y; }
        [StructLayout(LayoutKind.Sequential)]
        private struct SIZE { public int cx, cy; }
        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        private struct BLENDFUNCTION
        {
            public byte BlendOp;
            public byte BlendFlags;
            public byte SourceConstantAlpha;
            public byte AlphaFormat;
        }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, ref POINT pptDst, ref SIZE psize, IntPtr hdcSrc, ref POINT pptSrc, int crKey, ref BLENDFUNCTION pblend, int dwFlags);
        [DllImport("user32.dll")]
        private static extern IntPtr GetDC(IntPtr hWnd);
        [DllImport("user32.dll")]
        private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);
        [DllImport("gdi32.dll")]
        private static extern IntPtr CreateCompatibleDC(IntPtr hDC);
        [DllImport("gdi32.dll")]
        private static extern bool DeleteDC(IntPtr hdc);
        [DllImport("gdi32.dll")]
        private static extern IntPtr SelectObject(IntPtr hDC, IntPtr hObject);
        [DllImport("gdi32.dll")]
        private static extern bool DeleteObject(IntPtr hObject);
        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        private bool _visible;

        public LayeredOverlayWindow(string title)
        {
            var cp = new CreateParams
            {
                Caption = title,
                Style = WS_POPUP,
                ExStyle = WS_EX_LAYERED | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_TOPMOST,
                X = -10000,
                Y = -10000,
                Width = 10,
                Height = 10
            };
            CreateHandle(cp);
        }

        public void RenderBitmap(Bitmap bmp, int x, int y, IntPtr insertAfterHwnd)
        {
            if (Handle == IntPtr.Zero || bmp == null) return;
            IntPtr screenDc = GetDC(IntPtr.Zero);
            IntPtr memDc = CreateCompatibleDC(screenDc);
            IntPtr hBitmap = IntPtr.Zero;
            IntPtr oldBitmap = IntPtr.Zero;
            try
            {
                hBitmap = bmp.GetHbitmap(Color.FromArgb(0));
                oldBitmap = SelectObject(memDc, hBitmap);

                var size = new SIZE { cx = bmp.Width, cy = bmp.Height };
                var srcPt = new POINT { x = 0, y = 0 };
                var dstPt = new POINT { x = x, y = y };
                var blend = new BLENDFUNCTION
                {
                    BlendOp = AC_SRC_OVER,
                    BlendFlags = 0,
                    SourceConstantAlpha = 255,
                    AlphaFormat = AC_SRC_ALPHA
                };

                UpdateLayeredWindow(Handle, screenDc, ref dstPt, ref size, memDc, ref srcPt, 0, ref blend, ULW_ALPHA);

                if (!_visible)
                {
                    ShowWindow(Handle, SW_SHOWNOACTIVATE);
                    _visible = true;
                }
                SetWindowPos(Handle, insertAfterHwnd, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_NOOWNERZORDER);
            }
            finally
            {
                if (oldBitmap != IntPtr.Zero) SelectObject(memDc, oldBitmap);
                if (hBitmap != IntPtr.Zero) DeleteObject(hBitmap);
                DeleteDC(memDc);
                ReleaseDC(IntPtr.Zero, screenDc);
            }
        }

        public void HideOverlay()
        {
            if (_visible && Handle != IntPtr.Zero)
            {
                ShowWindow(Handle, SW_HIDE);
                _visible = false;
            }
        }

        public void Dispose()
        {
            if (Handle != IntPtr.Zero)
            {
                DestroyHandle();
            }
        }
    }

    /// <summary>
    /// Lightweight background daemon that tracks the active WeaselServer candidate window
    /// and synchronizes the dynamic animated backdrop (behind Weasel) + top golden dragon (above mecha_core).
    /// </summary>
    public static class WeaselFxOverlayDaemon
    {
        public const string MUTEX_NAME = "Local\\WeaselRimeIceSkinFxDaemon_v1";
        public const string STOP_EVENT_NAME = "Local\\WeaselRimeIceSkinFxStop_v1";

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT { public int Left, Top, Right, Bottom; }

        private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        private const int GWL_STYLE = -16;
        private const int GWL_EXSTYLE = -20;
        private const uint WS_POPUP_U = 0x80000000;
        private const int WS_EX_TOOLWINDOW_I = 0x00000080;
        private const int WS_EX_NOACTIVATE_I = 0x08000000;
        private const int WS_EX_TOPMOST_I = 0x00000008;

        [DllImport("user32.dll")]
        private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);
        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hWnd);
        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);
        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);
        [DllImport("user32.dll", SetLastError = true)]
        private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

        public static void SignalStop()
        {
            try
            {
                using (var ev = EventWaitHandle.OpenExisting(STOP_EVENT_NAME))
                {
                    ev.Set();
                }
            }
            catch { }
        }

        public static bool IsDaemonRunning()
        {
            bool created;
            try
            {
                using (var m = new Mutex(false, MUTEX_NAME, out created))
                {
                    return !created;
                }
            }
            catch
            {
                return false;
            }
        }

        public static void Run(string userDirFull)
        {
            bool createdNew;
            using (var mutex = new Mutex(true, MUTEX_NAME, out createdNew))
            {
                if (!createdNew) return; // Already running

                using (var stopEvent = new EventWaitHandle(false, EventResetMode.ManualReset, STOP_EVENT_NAME))
                using (var backWnd = new LayeredOverlayWindow("WeaselSkinFxBackdrop"))
                using (var dragonWnd = new LayeredOverlayWindow("WeaselSkinFxDragon"))
                {
                    var sw = Stopwatch.StartNew();
                    var json = new JavaScriptSerializer();

                    string activeSkin = "mecha_core";
                    int cornerRadius = 6;
                    int shadowInset = 10;
                    var fxCfg = SkinFxConfig.CreateDefault();
                    DateTime lastCfgCheck = DateTime.MinValue;
                    DateTime lastPidCheck = DateTime.MinValue;
                    HashSet<uint> weaselPids = new HashSet<uint>();

                    while (!stopEvent.WaitOne(0))
                    {
                        try
                        {
                            var now = DateTime.UtcNow;

                            // Refresh config & active skin every 0.8s
                            if ((now - lastCfgCheck).TotalSeconds >= 0.8)
                            {
                                lastCfgCheck = now;
                                ReloadState(userDirFull, json, ref activeSkin, ref cornerRadius, ref shadowInset, ref fxCfg);
                            }

                            // Refresh WeaselServer PIDs every 2.0s (used to filter out tiny 32x32 Weasel status popups)
                            if ((now - lastPidCheck).TotalSeconds >= 2.0)
                            {
                                lastPidCheck = now;
                                weaselPids.Clear();
                                try
                                {
                                    foreach (var p in Process.GetProcessesByName("WeaselServer"))
                                    {
                                        weaselPids.Add((uint)p.Id);
                                        p.Dispose();
                                    }
                                }
                                catch { }
                            }

                            if (!fxCfg.fx_enabled && !fxCfg.dragon_enabled)
                            {
                                backWnd.HideOverlay();
                                dragonWnd.HideOverlay();
                                Application.DoEvents();
                                if (stopEvent.WaitOne(180)) break;
                                continue;
                            }

                            RECT wRect;
                            IntPtr weaselHwnd = FindWeaselCandidateWindow(weaselPids, backWnd.Handle, dragonWnd.Handle, out wRect);
                            if (weaselHwnd == IntPtr.Zero)
                            {
                                backWnd.HideOverlay();
                                dragonWnd.HideOverlay();
                                Application.DoEvents();
                                if (stopEvent.WaitOne(50)) break;
                                continue;
                            }

                            int rawW = wRect.Right - wRect.Left;
                            int rawH = wRect.Bottom - wRect.Top;
                            // Inset to match inner candidate box excluding Weasel outer shadow margins
                            int inset = (shadowInset > 0 && rawW > shadowInset * 2 + 40 && rawH > shadowInset * 2 + 24) ? shadowInset : 0;
                            int bx = wRect.Left + inset;
                            int by = wRect.Top + inset;
                            int bw = Math.Max(20, rawW - inset * 2);
                            int bh = Math.Max(20, rawH - inset * 2);

                            double t = sw.Elapsed.TotalSeconds;

                            // 1. Render animated backdrop + flowing gradient border directly behind Weasel candidate window
                            if (fxCfg.fx_enabled)
                            {
                                using (var bmp = new Bitmap(bw, bh, PixelFormat.Format32bppPArgb))
                                using (var g = Graphics.FromImage(bmp))
                                {
                                    g.Clear(Color.Transparent);
                                    var r = new Rectangle(0, 0, bw, bh);
                                    SkinFxRenderer.DrawDynamicBackdrop(g, r, cornerRadius, activeSkin, t, fxCfg.backdrop_opacity);
                                    SkinFxRenderer.DrawGradientBorder(g, r, cornerRadius, activeSkin, t, 2.2f);
                                    backWnd.RenderBitmap(bmp, bx, by, weaselHwnd);
                                }
                            }
                            else
                            {
                                backWnd.HideOverlay();
                            }

                            // 2. Render top golden dragon on mecha_core (perched along top border)
                            bool showDragon = fxCfg.dragon_enabled &&
                                              string.Equals(activeSkin, "mecha_core", StringComparison.OrdinalIgnoreCase);
                            if (showDragon)
                            {
                                var candRect = new Rectangle(bx, by, bw, bh);
                                var drRect = SkinFxRenderer.ComputeDragonBounds(candRect);
                                int pad = 10;
                                int dw = drRect.Width + pad * 2;
                                int dh = drRect.Height + pad * 2;
                                using (var dbmp = new Bitmap(dw, dh, PixelFormat.Format32bppPArgb))
                                using (var g = Graphics.FromImage(dbmp))
                                {
                                    g.Clear(Color.Transparent);
                                    SkinFxRenderer.DrawTopDragon(g, new Rectangle(pad, pad, drRect.Width, drRect.Height), t);
                                    dragonWnd.RenderBitmap(dbmp, drRect.X - pad, drRect.Y - pad, LayeredOverlayWindow.HWND_TOPMOST);
                                }
                            }
                            else
                            {
                                dragonWnd.HideOverlay();
                            }

                            Application.DoEvents();
                            if (stopEvent.WaitOne(33)) break; // ~30fps smooth animation
                        }
                        catch
                        {
                            // Never crash daemon on transient Win32/GDI+ race conditions
                            if (stopEvent.WaitOne(100)) break;
                        }
                    }

                    backWnd.HideOverlay();
                    dragonWnd.HideOverlay();
                }
            }
        }

        /// <summary>
        /// Finds the active Weasel TSF candidate window across ALL processes.
        /// Under Windows TSF, weaselx64.dll creates the candidate panel INSIDE the target
        /// app's process (Chrome, Electron, WeChat, Notepad, etc.) with class "WeaselPanel" (0.17.4+)
        /// or "ATL:xxxxxxxx" (<=0.17.4) and TSF popup styles (WS_POPUP | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE).
        /// </summary>
        private static IntPtr FindWeaselCandidateWindow(HashSet<uint> weaselPids, IntPtr selfBack, IntPtr selfDragon, out RECT foundRect)
        {
            IntPtr found = IntPtr.Zero;
            RECT bestRect = new RECT();
            int bestScore = -1;

            EnumWindows((hwnd, lparam) =>
            {
                if (hwnd == selfBack || hwnd == selfDragon) return true;
                if (!IsWindowVisible(hwnd)) return true;

                var sb = new StringBuilder(64);
                if (GetClassName(hwnd, sb, sb.Capacity) <= 0) return true;
                string cls = sb.ToString();

                bool isWeaselPanel = string.Equals(cls, "WeaselPanel", StringComparison.OrdinalIgnoreCase);
                bool isAtl = cls.StartsWith("ATL:", StringComparison.Ordinal);
                bool isLegacyWeasel = string.Equals(cls, "Weasel", StringComparison.OrdinalIgnoreCase);
                if (!isWeaselPanel && !isAtl && !isLegacyWeasel) return true;

                uint style = unchecked((uint)GetWindowLong(hwnd, GWL_STYLE));
                int exStyle = GetWindowLong(hwnd, GWL_EXSTYLE);
                bool isTsfPopup = ((style & WS_POPUP_U) != 0) &&
                                  ((exStyle & WS_EX_TOOLWINDOW_I) != 0) &&
                                  ((exStyle & WS_EX_NOACTIVATE_I) != 0);

                uint pid;
                GetWindowThreadProcessId(hwnd, out pid);
                bool belongsToWeasel = weaselPids.Contains(pid);

                if (!isTsfPopup && !belongsToWeasel) return true;

                RECT r;
                if (!GetWindowRect(hwnd, out r)) return true;
                int w = r.Right - r.Left;
                int h = r.Bottom - r.Top;
                if (w < 60 || h < 28 || w > 2200 || h > 1000) return true;

                // Exclude tiny WeaselServer status indicator (e.g. 32x32 / 64x64 中/英 switch popup)
                if (w < 120 && h < 120 && belongsToWeasel) return true;

                int score = (isWeaselPanel ? 300 : (isAtl ? 150 : 100))
                          + (((exStyle & WS_EX_TOPMOST_I) != 0) ? 50 : 0)
                          + Math.Min(40, w / 20);
                if (score > bestScore)
                {
                    bestScore = score;
                    found = hwnd;
                    bestRect = r;
                }
                return true;
            }, IntPtr.Zero);

            foundRect = bestRect;
            return found;
        }

        private static void ReloadState(string userDirFull, JavaScriptSerializer json, ref string activeSkin, ref int cornerRadius, ref int shadowInset, ref SkinFxConfig fxCfg)
        {
            try
            {
                string cfgPath = Path.Combine(userDirFull, "skin-fx-config.json");
                if (File.Exists(cfgPath))
                {
                    var loaded = json.Deserialize<SkinFxConfig>(File.ReadAllText(cfgPath, Encoding.UTF8));
                    if (loaded != null) fxCfg = loaded;
                }
            }
            catch { }

            try
            {
                string yamlPath = Path.Combine(userDirFull, "weasel.custom.yaml");
                if (File.Exists(yamlPath))
                {
                    string text = File.ReadAllText(yamlPath, Encoding.UTF8);
                    var mSkin = Regex.Match(text, @"style/color_scheme:\s*([A-Za-z0-9_\-]+)");
                    if (mSkin.Success) activeSkin = mSkin.Groups[1].Value.Trim();

                    var mRad = Regex.Match(text, @"style/layout/corner_radius:\s*(\d+)");
                    int rad;
                    if (mRad.Success && int.TryParse(mRad.Groups[1].Value, out rad)) cornerRadius = rad;

                    var mSh = Regex.Match(text, @"style/layout/shadow_radius:\s*(\d+)");
                    int sh;
                    if (mSh.Success && int.TryParse(mSh.Groups[1].Value, out sh)) shadowInset = sh;
                }
            }
            catch { }
        }
    }
}
