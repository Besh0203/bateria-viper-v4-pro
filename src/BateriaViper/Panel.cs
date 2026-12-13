using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;

namespace BateriaViper
{
    /// <summary>Dibuja el panel del modo escritorio: tarjeta oscura con anillo de batería, mouse, porcentaje y rayo.</summary>
    internal static class Panel
    {
        public static readonly Color VerdeRazer = Color.FromArgb(68, 214, 44);
        public static string Fuente = "Segoe UI";

        static GraphicsPath Redondeado(RectangleF r, float rad)
        {
            var p = new GraphicsPath();
            float d = rad * 2;
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        /// <param name="pct">-1 = sin lectura</param>
        public static Bitmap Render(float s, int pct, bool cargando, Color colorAnillo, bool mover, int alphaFondo = 238)
        {
            int W = (int)Math.Round(132 * s), H = (int)Math.Round(156 * s);
            var bmp = new Bitmap(W, H, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                g.Clear(Color.Transparent);

                // Tarjeta
                var card = new RectangleF(1 * s, 1 * s, W - 2 * s, H - 2 * s);
                using (var path = Redondeado(card, 16 * s))
                {
                    if (alphaFondo > 0) using (var b = new SolidBrush(Color.FromArgb(alphaFondo, 16, 17, 18))) g.FillPath(b, path);
                    Color borde = mover ? Color.FromArgb(230, VerdeRazer) : Color.FromArgb(alphaFondo == 0 ? 0 : 70, VerdeRazer);
                    using (var p = new Pen(borde, (mover ? 1.6f : 1f) * s) { DashStyle = mover ? DashStyle.Dash : DashStyle.Solid }) g.DrawPath(p, path);
                }

                // Agarradera para cambiar el tamaño (esquina inferior derecha)
                using (var p = new Pen(Color.FromArgb(alphaFondo == 0 && !mover ? 0 : 90, 200, 200, 200), 1.2f * s))
                    for (int k = 1; k <= 3; k++)
                        g.DrawLine(p, W - (4 + 4 * k) * s, H - 4 * s, W - 4 * s, H - (4 + 4 * k) * s);

                // Anillo
                float cx = W / 2f, cy = 62 * s, R = 40 * s, grosor = 7 * s;
                var aro = new RectangleF(cx - R, cy - R, 2 * R, 2 * R);
                using (var p = new Pen(Color.FromArgb(255, 42, 44, 46), grosor)) g.DrawEllipse(p, aro);
                if (pct > 0)
                    using (var p = new Pen(colorAnillo, grosor) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                        g.DrawArc(p, aro, -90, 360f * Math.Min(100, pct) / 100f);

                // Mouse en el centro
                Color linea = pct < 0 ? Color.FromArgb(120, 120, 120) : colorAnillo;
                var cuerpo = new RectangleF(cx - 11 * s, cy - 17 * s, 22 * s, 34 * s);
                using (var path = Redondeado(cuerpo, 11 * s))
                using (var p = new Pen(linea, 2.4f * s)) g.DrawPath(p, path);
                using (var p = new Pen(linea, 2.4f * s) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    g.DrawLine(p, cx, cy - 12 * s, cx, cy - 5 * s);

                // Rayo si está cargando
                if (cargando && pct >= 0)
                {
                    float bx = cx + R * 0.62f, by = cy - R * 1.02f, h = 22 * s, w = 13 * s;
                    var pts = new[]
                    {
                        new PointF(bx + w * 0.62f, by), new PointF(bx + w * 0.05f, by + h * 0.58f),
                        new PointF(bx + w * 0.45f, by + h * 0.58f), new PointF(bx + w * 0.30f, by + h),
                        new PointF(bx + w * 0.95f, by + h * 0.38f), new PointF(bx + w * 0.55f, by + h * 0.38f),
                    };
                    using (var bp = new GraphicsPath())
                    {
                        bp.AddPolygon(pts);
                        using (var p = new Pen(Color.FromArgb(16, 17, 18), 3 * s) { LineJoin = LineJoin.Round }) g.DrawPath(p, bp);
                        using (var b = new SolidBrush(Color.FromArgb(255, 214, 10))) g.FillPath(b, bp);
                    }
                }

                // Porcentaje
                string txt = pct < 0 ? "--%" : pct + "%";
                using (var fam = new FontFamily(Fuente))
                using (var tp = new GraphicsPath())
                {
                    tp.AddString(txt, fam, (int)FontStyle.Bold, 22 * s, PointF.Empty, StringFormat.GenericTypographic);
                    var b = tp.GetBounds();
                    using (var m = new Matrix()) { m.Translate(cx - b.Width / 2 - b.X, 114 * s - b.Y); tp.Transform(m); }
                    if (alphaFondo < 160) using (var po = new Pen(Color.FromArgb(220, 0, 0, 0), 4 * s) { LineJoin = LineJoin.Round }) g.DrawPath(po, tp);
                    using (var br = new SolidBrush(pct < 0 ? Color.FromArgb(150, 150, 150) : Color.White)) g.FillPath(br, tp);
                }

                // Nombre
                using (var f = new Font(Fuente, 8.5f * s, FontStyle.Regular, GraphicsUnit.Pixel))
                using (var br = new SolidBrush(Color.FromArgb(140, 160, 170, 160)))
                {
                    var sf = new StringFormat { Alignment = StringAlignment.Center };
                    string nombre = cargando && pct >= 0 ? "VIPER V4 PRO · CARGANDO" : "VIPER V4 PRO";
                    if (alphaFondo < 160)
                        using (var sb = new SolidBrush(Color.FromArgb(200, 0, 0, 0)))
                            g.DrawString(nombre, f, sb, new RectangleF(1 * s, H - 17 * s, W, 14 * s), sf);   // sombra para leerse sin fondo
                    g.DrawString(nombre, f, br, new RectangleF(0, H - 18 * s, W, 14 * s), sf);
                }
            }
            return bmp;
        }
    }
}
