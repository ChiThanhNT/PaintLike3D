using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Numerics;

namespace PaintLike.Teddy
{
    
    /// Công cụ thao tác trên Lớp Phác Thảo 2D (Stage A trước khi click nút thực thi thuật toán 3D).

    public enum Sketch2DToolMode
    {
        DrawStroke,     // Vẽ nét phác thảo 2D bằng Chuột Trái
        EraseStroke,    // Tẩy xóa nét nháp 2D bằng Chuột Trái
        Move3DMesh      // Di chuyển hình 3D sang vị trí khác bằng Chuột Trái
    }

    
    /// Một nét phác thảo 2D tạm thời trong bộ đệm trước khi người dùng click nút chức năng 3D.

    public class SketchStroke2D
    {
        public List<PointF> Points { get; set; } = new List<PointF>();
        public Color StrokeColor { get; set; } = Color.FromArgb(37, 99, 235);
        public float StrokeWidth { get; set; } = 3.0f;
        public bool IsClosed { get; set; } = false;
        public bool IsSelfIntersecting { get; set; } = false;
        public TeddyCutPattern CutPattern { get; set; } = TeddyCutPattern.Freehand;
        public Vector2 CutRemoveNormal { get; set; } = new Vector2(0, -1);
        public string Label { get; set; } = "Nét #1";
        public string? PresetKey { get; set; } = null;
        public Color? PresetColor { get; set; } = null;

        public void RecalculateProperties()
        {
            if (Points == null || Points.Count < 2)
            {
                IsClosed = false;
                IsSelfIntersecting = false;
                return;
            }

            if (CutPattern != TeddyCutPattern.Freehand)
            {
                IsClosed = false;
                IsSelfIntersecting = false;
                return;
            }

            float endToStart = StrokeProcessor.Distance(Points[0], Points[Points.Count - 1]);
            IsClosed = endToStart < 3.0f || StrokeProcessor.IsClosedSurfaceStroke(Points);
            IsSelfIntersecting = Points.Count >= 4 && StrokeProcessor.IsSelfIntersecting(Points, IsClosed);
        }

        public SketchStroke2D Clone()
        {
            return new SketchStroke2D
            {
                Points = new List<PointF>(this.Points),
                StrokeColor = this.StrokeColor,
                StrokeWidth = this.StrokeWidth,
                IsClosed = this.IsClosed,
                IsSelfIntersecting = this.IsSelfIntersecting,
                CutPattern = this.CutPattern,
                CutRemoveNormal = this.CutRemoveNormal,
                Label = this.Label,
                PresetKey = this.PresetKey,
                PresetColor = this.PresetColor
            };
        }
    }

    
    /// [TV3-06B] Lớp Phác Thảo 2D Độc Lập (Persistent 2D Sketch Overlay Buffer).
    /// Quản lý toàn bộ nét vẽ nháp 2D khi kéo Chuột Trái, kiểm tra tự cắt, làm mượt/tẩy/nối kín 2D
    /// và hiển thị trực quan đè lên không gian 3D trước khi người dùng click nút áp dụng thuật toán 3D.

    public class TeddySketch2DLayer
    {
        private int _nextStrokeSeq = 1;

        public List<SketchStroke2D> Strokes { get; } = new List<SketchStroke2D>();
        public SketchStroke2D? SelectedStroke { get; set; } = null;

        public bool HasStrokes => Strokes.Count > 0;

        public SketchStroke2D? AddRawStroke(
            IReadOnlyList<PointF> rawPoints,
            Color color,
            float width,
            TeddyCutPattern cutPattern,
            float cutAmp,
            int cutPeriods,
            bool flipCut)
        {
            if (rawPoints == null || rawPoints.Count < 2)
                return null;

            float totalLen = StrokeProcessor.ComputePolylineLength(rawPoints, false);
            if (totalLen < 10f)
                return null;

            List<PointF> processedPts;
            Vector2 removeNorm = new Vector2(0, -1);

            if (cutPattern != TeddyCutPattern.Freehand)
            {
                processedPts = TeddyCutPatternGenerator.BuildPatternedCutPolyline(
                    rawPoints,
                    cutPattern,
                    cutAmp,
                    cutPeriods,
                    flipCut,
                    out _,
                    out _,
                    out removeNorm);

                if (processedPts.Count < 2)
                    return null;
            }
            else
            {
                // Làm mượt nhẹ và giữ mật độ điểm đồng đều cho nét vẽ tự do 2D
                var resampled = StrokeProcessor.ResampleUniform(rawPoints, 6.0f, false);
                processedPts = Smooth2DPolyline(resampled, 1);
                if (processedPts.Count < 2)
                    processedPts = new List<PointF>(rawPoints);
            }

            var stroke = new SketchStroke2D
            {
                Points = processedPts,
                StrokeColor = cutPattern != TeddyCutPattern.Freehand ? Color.FromArgb(225, 29, 72) : color,
                StrokeWidth = width,
                CutPattern = cutPattern,
                CutRemoveNormal = removeNorm,
                Label = cutPattern != TeddyCutPattern.Freehand
                    ? $"Cắt #{_nextStrokeSeq} ({TeddyCutPatternGenerator.GetPatternDisplayName(cutPattern)})"
                    : $"Nét #{_nextStrokeSeq}"
            };
            _nextStrokeSeq++;
            stroke.RecalculateProperties();

            Strokes.Add(stroke);
            SelectedStroke = stroke;
            return stroke;
        }

        
        /// Triển khai một hình mẫu (Khối Cầu, Khối Hộp, Gấu Teddy, Quả Cherry, Con Rắn) ở dạng nét phác thảo 2D thuần túy.
        /// Nếu đã có nét 2D trùng vị trí tâm, tự động dịch ngang gọn gàng để không đè lên nhau.
    
        public SketchStroke2D? AddPresetStroke(
            IReadOnlyList<PointF> points,
            Color strokeColor,
            Color presetColor,
            string presetKey,
            string displayName,
            Size viewport)
        {
            if (points == null || points.Count < 3)
                return null;

            var pts = new List<PointF>(points.Count + 1);
            foreach (var p in points) pts.Add(p);
            if (StrokeProcessor.Distance(pts[0], pts[pts.Count - 1]) > 1.0f)
                pts.Add(pts[0]);

            ComputeBounds(pts, out float minX, out float minY, out float maxX, out float maxY);
            PointF baseCenter = new PointF((minX + maxX) * 0.5f, (minY + maxY) * 0.5f);
            float halfW = (maxX - minX) * 0.5f;
            float halfH = (maxY - minY) * 0.5f;

            // Tìm vị trí dịch chuyển gần nhất không trùng tâm với các nét 2D đã triển khai
            var existingCenters = new List<PointF>(Strokes.Count);
            foreach (var s in Strokes)
            {
                if (s.Points.Count < 2) continue;
                ComputeBounds(s.Points, out float sMinX, out float sMinY, out float sMaxX, out float sMaxY);
                existingCenters.Add(new PointF((sMinX + sMaxX) * 0.5f, (sMinY + sMaxY) * 0.5f));
            }

            PointF chosenOffset = PointF.Empty;
            if (IsNearAnyCenter(baseCenter, existingCenters, 55f))
            {
                float stepX = MathF.Max(220f, halfW * 2.15f);
                float stepY = MathF.Max(140f, halfH * 1.4f);
                var offsets = new PointF[]
                {
                    new(stepX, 0f),
                    new(-stepX, 0f),
                    new(stepX * 1.85f, 0f),
                    new(-stepX * 1.85f, 0f),
                    new(0f, -stepY),
                    new(0f, stepY),
                    new(stepX, -stepY * 0.7f),
                    new(-stepX, -stepY * 0.7f),
                    new(stepX, stepY * 0.7f),
                    new(-stepX, stepY * 0.7f)
                };

                float margin = 36f;
                foreach (var off in offsets)
                {
                    PointF candCenter = new PointF(baseCenter.X + off.X, baseCenter.Y + off.Y);
                    if (viewport.Width > 200 && viewport.Height > 200)
                    {
                        if (candCenter.X - halfW < margin || candCenter.X + halfW > viewport.Width - margin ||
                            candCenter.Y - halfH < margin || candCenter.Y + halfH > viewport.Height - margin)
                            continue;
                    }
                    if (!IsNearAnyCenter(candCenter, existingCenters, 55f))
                    {
                        chosenOffset = off;
                        break;
                    }
                }
            }

            if (chosenOffset != PointF.Empty)
            {
                for (int i = 0; i < pts.Count; i++)
                    pts[i] = new PointF(pts[i].X + chosenOffset.X, pts[i].Y + chosenOffset.Y);
            }

            var stroke = new SketchStroke2D
            {
                Points = pts,
                StrokeColor = strokeColor,
                StrokeWidth = 2.8f,
                IsClosed = true,
                IsSelfIntersecting = false,
                CutPattern = TeddyCutPattern.Freehand,
                PresetKey = presetKey,
                PresetColor = presetColor,
                Label = $"2D: {displayName} #{_nextStrokeSeq}"
            };
            _nextStrokeSeq++;

            Strokes.Add(stroke);
            SelectedStroke = stroke;
            return stroke;
        }

        /// <summary>
        /// Chuyển đổi ngược một Khối 3D (TeddyMesh) về trạng thái nét vẽ phác thảo 2D (SketchStroke2D)
        /// khớp chính xác tọa độ, tỉ lệ thu phóng và góc nhìn hiện tại trên màn hình:
        /// - Nếu khối chưa bị biến đổi hình học/góc xoay: khôi phục nguyên bản biên 2D (bảo toàn PresetKey nếu có).
        /// - Nếu khối đã xoay 3D, đùn lồi/khoét lõm, cắt Zíc-zắc/Cong/Sóng, uốn cong hoặc nhập từ .OBJ:
        ///   trích xuất đường viền bóng chiếu ngoài (2D Projected Silhouette) khép kín & làm mượt bảo toàn thể tích Taubin 2D.
        /// </summary>
        public List<SketchStroke2D> ConvertMeshTo2DSketchStrokes(
            TeddyMesh mesh,
            VirtualTrackballCamera camera,
            Size viewport)
        {
            var created = new List<SketchStroke2D>();
            if (mesh == null || mesh.IsEmpty || mesh.Vertices.Count < 3 || mesh.Triangles.Count == 0)
                return created;

            if (viewport.Width < 50 || viewport.Height < 50)
                viewport = new Size(1000, 560);

            ComputeMeshWorldBounds(mesh, out Vector3 wMin, out Vector3 wMax);
            Vector3 centerWorld = (wMin + wMax) * 0.5f;
            Vector3 centerScreen3 = camera.ProjectToScreen(centerWorld, viewport);
            PointF center2D = new PointF(centerScreen3.X, centerScreen3.Y);

            // 1. Trường hợp Khối Cầu chưa biến đổi cấu trúc (kể cả đã di chuyển hoặc xoay): luôn có hình chiếu là Đường Tròn 2D
            if (!mesh.HasTopologyModified && mesh.SourcePresetKey == "Sphere")
            {
                float maxWorldRadius = 0f;
                foreach (var v in mesh.Vertices)
                {
                    float d = Vector3.Distance(v, centerWorld);
                    if (d > maxWorldRadius) maxWorldRadius = d;
                }
                float radiusPx = Math.Clamp(maxWorldRadius * camera.Zoom, 18f, 900f);
                var circlePts = new List<PointF>(65);
                const int segs = 64;
                for (int i = 0; i <= segs; i++)
                {
                    float a = (2f * MathF.PI * i) / segs;
                    circlePts.Add(new PointF(
                        center2D.X + radiusPx * MathF.Cos(a),
                        center2D.Y + radiusPx * MathF.Sin(a)));
                }

                var spStroke = CreateClosed2DStrokeFromLoop(
                    circlePts,
                    mesh.BaseColor,
                    presetKey: "Sphere",
                    labelPrefix: "2D: Khối Cầu");
                Strokes.Add(spStroke);
                SelectedStroke = spStroke;
                created.Add(spStroke);
                return created;
            }

            // 2. Trường hợp Khối Đa diện chuẩn (Khối Hộp, Tam Giác, Ngôi Sao, Hình Thang) chưa biến đổi & chưa xoay thủ công: khôi phục hình 2D gốc
            if (!mesh.HasTopologyModified &&
                !mesh.HasUserRotated &&
                (mesh.SourcePresetKey == "Cube" ||
                 mesh.SourcePresetKey == "Triangle" ||
                 mesh.SourcePresetKey == "Star" ||
                 mesh.SourcePresetKey == "Trapezoid") &&
                MathF.Abs(camera.Rotation.W) > 0.998f)
            {
                float maxVertDist = 0f;
                foreach (var v in mesh.Vertices)
                {
                    float d = Vector3.Distance(v, centerWorld);
                    if (d > maxVertDist) maxVertDist = d;
                }

                List<PointF> restoredPts;
                string labelPrefix;

                if (mesh.SourcePresetKey == "Triangle")
                {
                    float halfPx = Math.Clamp((maxVertDist / MathF.Sqrt(2.5f)) * camera.Zoom, 18f, 900f);
                    float halfW = halfPx * 1.08f;
                    float halfH = halfPx * 0.98f;
                    PointF[] triCorners =
                    {
                        new(center2D.X, center2D.Y - halfH),
                        new(center2D.X + halfW, center2D.Y + halfH),
                        new(center2D.X - halfW, center2D.Y + halfH),
                        new(center2D.X, center2D.Y - halfH)
                    };
                    restoredPts = TeddyCutPatternGenerator.SubdivideSharpPolyline(triCorners, 9f);
                    labelPrefix = "2D: Tam Giác";
                }
                else if (mesh.SourcePresetKey == "Star")
                {
                    float outerPx = Math.Clamp(maxVertDist * camera.Zoom, 20f, 900f);
                    float innerPx = outerPx * 0.42f;
                    PointF[] starCorners = new PointF[11];
                    for (int i = 0; i <= 10; i++)
                    {
                        float ang = -MathF.PI * 0.5f + (i % 10) * (MathF.PI / 5f);
                        float r = (i % 2 == 0) ? outerPx : innerPx;
                        starCorners[i] = new PointF(center2D.X + r * MathF.Cos(ang), center2D.Y + r * MathF.Sin(ang));
                    }
                    restoredPts = TeddyCutPatternGenerator.SubdivideSharpPolyline(starCorners, 9f);
                    labelPrefix = "2D: Ngôi Sao";
                }
                else if (mesh.SourcePresetKey == "Trapezoid")
                {
                    float botHalfPx = Math.Clamp((maxVertDist / 1.52f) * camera.Zoom, 20f, 900f);
                    float topHalfPx = botHalfPx * 0.56f;
                    float halfHPx = botHalfPx * 0.75f;
                    PointF[] trapCorners =
                    {
                        new(center2D.X - topHalfPx, center2D.Y - halfHPx),
                        new(center2D.X + topHalfPx, center2D.Y - halfHPx),
                        new(center2D.X + botHalfPx, center2D.Y + halfHPx),
                        new(center2D.X - botHalfPx, center2D.Y + halfHPx),
                        new(center2D.X - topHalfPx, center2D.Y - halfHPx)
                    };
                    restoredPts = TeddyCutPatternGenerator.SubdivideSharpPolyline(trapCorners, 9f);
                    labelPrefix = "2D: Hình Thang";
                }
                else
                {
                    float halfSizeWorld = maxVertDist / MathF.Sqrt(3f);
                    float halfPx = Math.Clamp(halfSizeWorld * camera.Zoom, 18f, 900f);
                    PointF[] sqCorners =
                    {
                        new(center2D.X - halfPx, center2D.Y - halfPx),
                        new(center2D.X + halfPx, center2D.Y - halfPx),
                        new(center2D.X + halfPx, center2D.Y + halfPx),
                        new(center2D.X - halfPx, center2D.Y + halfPx),
                        new(center2D.X - halfPx, center2D.Y - halfPx)
                    };
                    restoredPts = TeddyCutPatternGenerator.SubdivideSharpPolyline(sqCorners, 10f);
                    labelPrefix = "2D: Khối Hộp";
                }

                if (StrokeProcessor.Distance(restoredPts[0], restoredPts[restoredPts.Count - 1]) > 1.0f)
                    restoredPts.Add(restoredPts[0]);

                var polyStroke = CreateClosed2DStrokeFromLoop(
                    restoredPts,
                    mesh.BaseColor,
                    presetKey: mesh.SourcePresetKey,
                    labelPrefix: labelPrefix);
                Strokes.Add(polyStroke);
                SelectedStroke = polyStroke;
                created.Add(polyStroke);
                return created;
            }

            // 3. Trường hợp khối tạo từ nét 2D / Mẫu bài báo chưa bị cắt/đùn/uốn & mặt phẳng biên vẫn song song màn hình
            if (!mesh.HasTopologyModified &&
                mesh.DebugInfo != null &&
                mesh.DebugInfo.BoundaryPolygon3D.Count >= 4)
            {
                float minVZ = float.MaxValue, maxVZ = float.MinValue;
                var boundaryScreen = new List<PointF>(mesh.DebugInfo.BoundaryPolygon3D.Count + 1);
                foreach (var p3 in mesh.DebugInfo.BoundaryPolygon3D)
                {
                    Vector3 sp = camera.ProjectToScreen(p3, viewport);
                    if (sp.Z < minVZ) minVZ = sp.Z;
                    if (sp.Z > maxVZ) maxVZ = sp.Z;
                    boundaryScreen.Add(new PointF(sp.X, sp.Y));
                }

                if (maxVZ - minVZ < 3.0f && boundaryScreen.Count >= 4)
                {
                    if (StrokeProcessor.Distance(boundaryScreen[0], boundaryScreen[boundaryScreen.Count - 1]) > 1.0f)
                        boundaryScreen.Add(boundaryScreen[0]);

                    string labelPref = mesh.SourcePresetKey switch
                    {
                        "TeddySilhouette" => "2D: Gấu Teddy",
                        "Cherry" => "2D: Quả Cherry",
                        "Snake" => "2D: Con Rắn",
                        _ => "2D từ Khối 3D"
                    };

                    var exactStroke = CreateClosed2DStrokeFromLoop(
                        boundaryScreen,
                        mesh.BaseColor,
                        presetKey: mesh.SourcePresetKey,
                        labelPrefix: labelPref);
                    Strokes.Add(exactStroke);
                    SelectedStroke = exactStroke;
                    created.Add(exactStroke);
                    return created;
                }
            }

            // 4. Trường hợp tổng quát (đã xoay 3D sang góc mới, đã Đùn/Khoét, Cắt Zíc-zắc/Cong/Sóng, Uốn 3D hoặc nhập .OBJ):
            //     Chiếu toàn bộ lưới tam giác lên mặt phẳng ảnh 2D & trích xuất các đường viền bao ngoài khép kín (Silhouette).
            var silhouetteLoops = ExtractProjectedSilhouetteLoops(mesh, camera, viewport);
            foreach (var loop in silhouetteLoops)
            {
                if (loop.Count < 4) continue;
                var silStroke = CreateClosed2DStrokeFromLoop(
                    loop,
                    mesh.BaseColor,
                    presetKey: null,
                    labelPrefix: "2D từ Khối 3D");
                Strokes.Add(silStroke);
                SelectedStroke = silStroke;
                created.Add(silStroke);
            }

            return created;
        }

        private SketchStroke2D CreateClosed2DStrokeFromLoop(
            List<PointF> closedLoopPoints,
            Color baseColor,
            string? presetKey,
            string labelPrefix)
        {
            var openCheck = new List<PointF>(closedLoopPoints);
            if (openCheck.Count > 3 && StrokeProcessor.Distance(openCheck[0], openCheck[openCheck.Count - 1]) < 2.0f)
            {
                openCheck.RemoveAt(openCheck.Count - 1);
            }
            bool selfIntersects = openCheck.Count >= 4 && StrokeProcessor.IsSelfIntersecting(openCheck, true);

            Color outlineColor = Color.FromArgb(
                Math.Clamp((int)(baseColor.R * 0.82f), 20, 235),
                Math.Clamp((int)(baseColor.G * 0.78f), 20, 235),
                Math.Clamp((int)(baseColor.B * 0.82f), 20, 235));

            var stroke = new SketchStroke2D
            {
                Points = closedLoopPoints,
                StrokeColor = outlineColor,
                StrokeWidth = 2.8f,
                IsClosed = true,
                IsSelfIntersecting = selfIntersects,
                CutPattern = TeddyCutPattern.Freehand,
                PresetKey = presetKey,
                PresetColor = baseColor,
                Label = $"{labelPrefix} #{_nextStrokeSeq}"
            };
            _nextStrokeSeq++;
            return stroke;
        }

        private static void ComputeMeshWorldBounds(TeddyMesh mesh, out Vector3 min, out Vector3 max)
        {
            float minX = float.MaxValue, minY = float.MaxValue, minZ = float.MaxValue;
            float maxX = float.MinValue, maxY = float.MinValue, maxZ = float.MinValue;
            foreach (var v in mesh.Vertices)
            {
                if (v.X < minX) minX = v.X;
                if (v.Y < minY) minY = v.Y;
                if (v.Z < minZ) minZ = v.Z;
                if (v.X > maxX) maxX = v.X;
                if (v.Y > maxY) maxY = v.Y;
                if (v.Z > maxZ) maxZ = v.Z;
            }
            min = new Vector3(minX, minY, minZ);
            max = new Vector3(maxX, maxY, maxZ);
        }

        private static List<List<PointF>> ExtractProjectedSilhouetteLoops(
            TeddyMesh mesh,
            VirtualTrackballCamera camera,
            Size viewport)
        {
            var results = new List<List<PointF>>();
            int vCount = mesh.Vertices.Count;
            if (vCount < 3 || mesh.Triangles.Count == 0)
                return results;

            PointF[] screenVerts = new PointF[vCount];
            float minX = float.MaxValue, minY = float.MaxValue;
            float maxX = float.MinValue, maxY = float.MinValue;

            for (int i = 0; i < vCount; i++)
            {
                Vector3 sp = camera.ProjectToScreen(mesh.Vertices[i], viewport);
                screenVerts[i] = new PointF(sp.X, sp.Y);
                if (sp.X < minX) minX = sp.X;
                if (sp.Y < minY) minY = sp.Y;
                if (sp.X > maxX) maxX = sp.X;
                if (sp.Y > maxY) maxY = sp.Y;
            }

            float spanW = MathF.Max(4f, maxX - minX);
            float spanH = MathF.Max(4f, maxY - minY);
            float maxSpan = MathF.Max(spanW, spanH);
            float cellSize = Math.Clamp(maxSpan / 320f, 1.25f, 3.0f);

            const int pad = 4;
            int gw = Math.Max(12, (int)MathF.Ceiling(spanW / cellSize) + pad * 2);
            int gh = Math.Max(12, (int)MathF.Ceiling(spanH / cellSize) + pad * 2);
            float originX = minX - pad * cellSize;
            float originY = minY - pad * cellSize;

            bool[] mask = new bool[gw * gh];

            // 1. Điền hợp (Boolean Union) tất cả tam giác chiếu lên lưới con
            foreach (var tri in mesh.Triangles)
            {
                if (tri.V0 < 0 || tri.V0 >= vCount ||
                    tri.V1 < 0 || tri.V1 >= vCount ||
                    tri.V2 < 0 || tri.V2 >= vCount)
                    continue;

                float x0 = (screenVerts[tri.V0].X - originX) / cellSize;
                float y0 = (screenVerts[tri.V0].Y - originY) / cellSize;
                float x1 = (screenVerts[tri.V1].X - originX) / cellSize;
                float y1 = (screenVerts[tri.V1].Y - originY) / cellSize;
                float x2 = (screenVerts[tri.V2].X - originX) / cellSize;
                float y2 = (screenVerts[tri.V2].Y - originY) / cellSize;

                float area2 = (x1 - x0) * (y2 - y0) - (y1 - y0) * (x2 - x0);
                if (MathF.Abs(area2) < 1e-3f)
                    continue;

                if (area2 < 0f)
                {
                    (x1, x2) = (x2, x1);
                    (y1, y2) = (y2, y1);
                }

                float tMinX = MathF.Min(x0, MathF.Min(x1, x2));
                float tMaxX = MathF.Max(x0, MathF.Max(x1, x2));
                float tMinY = MathF.Min(y0, MathF.Min(y1, y2));
                float tMaxY = MathF.Max(y0, MathF.Max(y1, y2));

                int ix0 = Math.Clamp((int)MathF.Floor(tMinX), 1, gw - 2);
                int ix1 = Math.Clamp((int)MathF.Ceiling(tMaxX), 1, gw - 2);
                int iy0 = Math.Clamp((int)MathF.Floor(tMinY), 1, gh - 2);
                int iy1 = Math.Clamp((int)MathF.Ceiling(tMaxY), 1, gh - 2);

                float dx01 = x1 - x0, dy01 = y1 - y0;
                float dx12 = x2 - x1, dy12 = y2 - y1;
                float dx20 = x0 - x2, dy20 = y0 - y2;

                float tol01 = -0.08f * MathF.Sqrt(dx01 * dx01 + dy01 * dy01);
                float tol12 = -0.08f * MathF.Sqrt(dx12 * dx12 + dy12 * dy12);
                float tol20 = -0.08f * MathF.Sqrt(dx20 * dx20 + dy20 * dy20);

                for (int iy = iy0; iy <= iy1; iy++)
                {
                    float py = iy + 0.5f;
                    int rowOffset = iy * gw;
                    for (int ix = ix0; ix <= ix1; ix++)
                    {
                        if (mask[rowOffset + ix]) continue;
                        float px = ix + 0.5f;

                        float e01 = dx01 * (py - y0) - dy01 * (px - x0);
                        if (e01 < tol01) continue;
                        float e12 = dx12 * (py - y1) - dy12 * (px - x1);
                        if (e12 < tol12) continue;
                        float e20 = dx20 * (py - y2) - dy20 * (px - x2);
                        if (e20 < tol20) continue;

                        mask[rowOffset + ix] = true;
                    }
                }
            }

            // 2. Khử khe hở vi mô 1 ô giữa các cạnh tam giác giáp ranh
            bool[] cleaned = (bool[])mask.Clone();
            for (int iy = 1; iy < gh - 1; iy++)
            {
                int row = iy * gw;
                for (int ix = 1; ix < gw - 1; ix++)
                {
                    if (mask[row + ix]) continue;
                    int n = (mask[row - gw + ix] ? 1 : 0)
                          + (mask[row + gw + ix] ? 1 : 0)
                          + (mask[row + ix - 1] ? 1 : 0)
                          + (mask[row + ix + 1] ? 1 : 0);
                    if (n >= 3) cleaned[row + ix] = true;
                }
            }
            mask = cleaned;

            // 3. Sinh các cạnh biên có hướng (Directed Boundary Half-Edges):
            //    Dir 0: +X (Phải), Dir 1: +Y (Xuống), Dir 2: -X (Trái), Dir 3: -Y (Lên)
            int vStride = gw + 1;
            var outEdgesByVertex = new Dictionary<int, List<(int To, int Dir, int EdgeId)>>();
            var allEdges = new List<(int From, int To, int Dir)>();

            void AddBoundaryEdge(int fx, int fy, int tx, int ty, int dir)
            {
                int fromId = fy * vStride + fx;
                int toId = ty * vStride + tx;
                int edgeId = allEdges.Count;
                allEdges.Add((fromId, toId, dir));
                if (!outEdgesByVertex.TryGetValue(fromId, out var list))
                {
                    list = new List<(int To, int Dir, int EdgeId)>(2);
                    outEdgesByVertex[fromId] = list;
                }
                list.Add((toId, dir, edgeId));
            }

            for (int cy = 1; cy < gh - 1; cy++)
            {
                int row = cy * gw;
                for (int cx = 1; cx < gw - 1; cx++)
                {
                    if (!mask[row + cx]) continue;

                    if (!mask[row - gw + cx]) AddBoundaryEdge(cx, cy, cx + 1, cy, 0);         // Cạnh trên -> sang Phải
                    if (!mask[row + cx + 1])  AddBoundaryEdge(cx + 1, cy, cx + 1, cy + 1, 1); // Cạnh phải -> đi Xuống
                    if (!mask[row + gw + cx]) AddBoundaryEdge(cx + 1, cy + 1, cx, cy + 1, 2); // Cạnh dưới -> sang Trái
                    if (!mask[row + cx - 1])  AddBoundaryEdge(cx, cy + 1, cx, cy, 3);         // Cạnh trái -> đi Lên
                }
            }

            if (allEdges.Count < 4)
                return results;

            // 4. Lần theo các chu trình biên khép kín (ưu tiên rẽ phải tại đỉnh yên ngựa để không tự cắt hình số 8)
            bool[] usedEdge = new bool[allEdges.Count];
            var candidateOuterLoops = new List<(List<PointF> Loop, float AreaPx)>();

            for (int startEdge = 0; startEdge < allEdges.Count; startEdge++)
            {
                if (usedEdge[startEdge]) continue;

                var gridRing = new List<PointF>(128);
                int currEdge = startEdge;
                int guard = 0;

                while (!usedEdge[currEdge] && guard++ <= allEdges.Count + 4)
                {
                    usedEdge[currEdge] = true;
                    var (fromV, toV, dir) = allEdges[currEdge];
                    int gx = fromV % vStride;
                    int gy = fromV / vStride;
                    gridRing.Add(new PointF(originX + gx * cellSize, originY + gy * cellSize));

                    if (!outEdgesByVertex.TryGetValue(toV, out var nextCandidates))
                        break;

                    int chosenEdge = -1;
                    int[] dirPriority = new int[] { (dir + 1) % 4, dir, (dir + 3) % 4, (dir + 2) % 4 };
                    foreach (int prefDir in dirPriority)
                    {
                        for (int k = 0; k < nextCandidates.Count; k++)
                        {
                            var cand = nextCandidates[k];
                            if (!usedEdge[cand.EdgeId] && cand.Dir == prefDir)
                            {
                                chosenEdge = cand.EdgeId;
                                break;
                            }
                        }
                        if (chosenEdge >= 0) break;
                    }

                    if (chosenEdge < 0)
                        break;
                    currEdge = chosenEdge;
                }

                if (gridRing.Count < 4)
                    continue;

                float signedArea = ComputeSignedAreaScreen(gridRing);
                // Trong hệ trục màn hình (X phải, Y xuống), biên bao ngoài có signedArea > 0 (lỗ thủng bên trong có signedArea < 0)
                if (signedArea <= 12f)
                    continue;

                var smoothed = SmoothClosedLoopTaubin(gridRing, iterations: 4, lambda: 0.46f, mu: -0.48f);
                var resampled = StrokeProcessor.ResampleUniform(smoothed, 6.0f, closeLoop: true);
                if (resampled.Count < 4)
                    resampled = smoothed;

                // Đảm bảo vòng 2D tuyệt đối không tự cắt để có thể [Tạo Khối 3D] ngược lại ngay lập tức
                for (int relax = 0; relax < 4 && StrokeProcessor.IsSelfIntersecting(resampled, true); relax++)
                {
                    resampled = RelaxClosedLoopLaplacian(resampled, 0.35f);
                }

                if (resampled.Count >= 4)
                {
                    var finalPts = new List<PointF>(resampled.Count + 1);
                    finalPts.AddRange(resampled);
                    if (StrokeProcessor.Distance(finalPts[0], finalPts[finalPts.Count - 1]) > 0.5f)
                        finalPts.Add(finalPts[0]);
                    candidateOuterLoops.Add((finalPts, signedArea));
                }
            }

            if (candidateOuterLoops.Count == 0)
                return results;

            candidateOuterLoops.Sort((a, b) => b.AreaPx.CompareTo(a.AreaPx));
            float maxArea = candidateOuterLoops[0].AreaPx;
            foreach (var item in candidateOuterLoops)
            {
                if (item.AreaPx >= 95f || item.AreaPx >= maxArea * 0.25f)
                {
                    results.Add(item.Loop);
                }
            }

            return results;
        }

        private static float ComputeSignedAreaScreen(IReadOnlyList<PointF> ring)
        {
            int n = ring.Count;
            if (n < 3) return 0f;
            float sum = 0f;
            for (int i = 0; i < n; i++)
            {
                PointF a = ring[i];
                PointF b = ring[(i + 1) % n];
                sum += (a.X * b.Y - b.X * a.Y);
            }
            return sum * 0.5f;
        }

        private static List<PointF> SmoothClosedLoopTaubin(IReadOnlyList<PointF> ring, int iterations, float lambda, float mu)
        {
            int n = ring.Count;
            if (n < 4) return new List<PointF>(ring);

            PointF[] curr = new PointF[n];
            PointF[] next = new PointF[n];
            for (int i = 0; i < n; i++) curr[i] = ring[i];

            void Step(float factor)
            {
                for (int i = 0; i < n; i++)
                {
                    PointF prev = curr[(i + n - 1) % n];
                    PointF self = curr[i];
                    PointF succ = curr[(i + 1) % n];
                    float avgX = (prev.X + succ.X) * 0.5f;
                    float avgY = (prev.Y + succ.Y) * 0.5f;
                    next[i] = new PointF(
                        self.X + factor * (avgX - self.X),
                        self.Y + factor * (avgY - self.Y));
                }
                (curr, next) = (next, curr);
            }

            for (int iter = 0; iter < iterations; iter++)
            {
                Step(lambda);
                Step(mu);
            }

            return new List<PointF>(curr);
        }

        private static List<PointF> RelaxClosedLoopLaplacian(IReadOnlyList<PointF> ring, float factor)
        {
            int n = ring.Count;
            if (n < 4) return new List<PointF>(ring);
            var outList = new List<PointF>(n);
            for (int i = 0; i < n; i++)
            {
                PointF prev = ring[(i + n - 1) % n];
                PointF self = ring[i];
                PointF succ = ring[(i + 1) % n];
                float avgX = (prev.X + succ.X) * 0.5f;
                float avgY = (prev.Y + succ.Y) * 0.5f;
                outList.Add(new PointF(
                    self.X + factor * (avgX - self.X),
                    self.Y + factor * (avgY - self.Y)));
            }
            return outList;
        }

        private static void ComputeBounds(IReadOnlyList<PointF> pts, out float minX, out float minY, out float maxX, out float maxY)
        {
            minX = float.MaxValue; minY = float.MaxValue;
            maxX = float.MinValue; maxY = float.MinValue;
            foreach (var p in pts)
            {
                if (p.X < minX) minX = p.X;
                if (p.Y < minY) minY = p.Y;
                if (p.X > maxX) maxX = p.X;
                if (p.Y > maxY) maxY = p.Y;
            }
        }

        private static bool IsNearAnyCenter(PointF pt, List<PointF> centers, float threshold)
        {
            foreach (var c in centers)
            {
                if (StrokeProcessor.Distance(pt, c) < threshold)
                    return true;
            }
            return false;
        }

        public SketchStroke2D? HitTest(PointF pt, float threshold = 11f)
        {
            SketchStroke2D? best = null;
            float bestDist = threshold;

            for (int idx = Strokes.Count - 1; idx >= 0; idx--)
            {
                var s = Strokes[idx];
                if (s.Points.Count < 2) continue;

                float minD = MinDistanceToStroke(pt, s.Points, s.IsClosed);
                if (minD <= bestDist)
                {
                    bestDist = minD;
                    best = s;
                }
            }

            return best;
        }

        public bool EraseAt(PointF pt, float radius = 16f)
        {
            bool changed = false;
            for (int i = Strokes.Count - 1; i >= 0; i--)
            {
                var s = Strokes[i];
                if (MinDistanceToStroke(pt, s.Points, s.IsClosed) <= radius)
                {
                    if (SelectedStroke == s) SelectedStroke = null;
                    Strokes.RemoveAt(i);
                    changed = true;
                }
            }
            return changed;
        }

        public bool CloseSelectedOrLastStroke()
        {
            var target = SelectedStroke ?? (Strokes.Count > 0 ? Strokes[Strokes.Count - 1] : null);
            if (target == null || target.Points.Count < 3) return false;

            target.CutPattern = TeddyCutPattern.Freehand;
            PointF first = target.Points[0];
            PointF last = target.Points[target.Points.Count - 1];
            if (StrokeProcessor.Distance(first, last) > 2.0f)
            {
                // Nối thêm đoạn đóng từ điểm cuối về điểm đầu một cách mượt mà
                var bridge = TeddyCutPatternGenerator.SubdivideSharpPolyline(new[] { last, first }, 8f);
                for (int i = 1; i < bridge.Count; i++)
                    target.Points.Add(bridge[i]);
            }

            target.IsClosed = true;
            target.IsSelfIntersecting = StrokeProcessor.IsSelfIntersecting(target.Points, true);
            return true;
        }

        public bool SmoothSelectedOrLastStroke()
        {
            var target = SelectedStroke ?? (Strokes.Count > 0 ? Strokes[Strokes.Count - 1] : null);
            if (target == null || target.Points.Count < 4) return false;

            target.Points = Smooth2DPolyline(target.Points, 2);
            target.RecalculateProperties();
            return true;
        }

        public bool RemoveSelectedOrLastStroke()
        {
            if (SelectedStroke != null && Strokes.Remove(SelectedStroke))
            {
                SelectedStroke = Strokes.Count > 0 ? Strokes[Strokes.Count - 1] : null;
                return true;
            }
            if (Strokes.Count > 0)
            {
                Strokes.RemoveAt(Strokes.Count - 1);
                SelectedStroke = Strokes.Count > 0 ? Strokes[Strokes.Count - 1] : null;
                return true;
            }
            return false;
        }

        public void Clear()
        {
            Strokes.Clear();
            SelectedStroke = null;
        }

        public List<SketchStroke2D> CloneStrokes()
        {
            var list = new List<SketchStroke2D>(Strokes.Count);
            foreach (var s in Strokes) list.Add(s.Clone());
            return list;
        }

        public void RestoreStrokes(IEnumerable<SketchStroke2D> source)
        {
            Strokes.Clear();
            if (source != null)
            {
                foreach (var s in source) Strokes.Add(s.Clone());
            }
            SelectedStroke = Strokes.Count > 0 ? Strokes[Strokes.Count - 1] : null;
            _nextStrokeSeq = Math.Max(_nextStrokeSeq, Strokes.Count + 1);
        }

        public void RenderOverlay(
            Graphics g,
            IReadOnlyList<PointF>? activeDragStroke,
            Color activeColor,
            Sketch2DToolMode toolMode,
            Point mousePos,
            bool isMouseInside,
            TeddyCutPattern activeCutPattern,
            float cutAmp,
            int cutPeriods,
            bool flipCut)
        {
            SmoothingMode oldMode = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            // 1. Vẽ tất cả các nét nháp 2D đã lưu trong bộ đệm
            for (int idx = 0; idx < Strokes.Count; idx++)
            {
                var stroke = Strokes[idx];
                if (stroke.Points.Count < 2) continue;

                bool isSelected = stroke == SelectedStroke;
                bool isCut = stroke.CutPattern != TeddyCutPattern.Freehand;

                // Nếu nét được chọn: Vẽ hào quang Cyan + Bounding box
                if (isSelected)
                {
                    using (Pen glowPen = new Pen(Color.FromArgb(90, 6, 182, 212), stroke.StrokeWidth + 7f))
                    {
                        glowPen.StartCap = LineCap.Round;
                        glowPen.EndCap = LineCap.Round;
                        glowPen.LineJoin = LineJoin.Round;
                        g.DrawLines(glowPen, stroke.Points.ToArray());
                    }

                    DrawStrokeBoundingBox(g, stroke.Points);
                }

                // Nếu nét tự cắt nhau: Vẽ nền cảnh báo đỏ cam
                Color drawColor = stroke.IsSelfIntersecting
                    ? Color.FromArgb(225, 29, 72)
                    : stroke.StrokeColor;

                // Nếu là hình 2D kín có màu gốc (hình mẫu hoặc chuyển từ Khối 3D về 2D): Tô phủ trong suốt rất nhẹ để dễ nhận diện là hình vẽ 2D
                if (!isCut && stroke.IsClosed && (stroke.PresetColor.HasValue || !string.IsNullOrEmpty(stroke.PresetKey)) && stroke.Points.Count >= 3)
                {
                    Color tintBase = stroke.PresetColor ?? stroke.StrokeColor;
                    using (SolidBrush fill2D = new SolidBrush(Color.FromArgb(28, tintBase)))
                    {
                        g.FillPolygon(fill2D, stroke.Points.ToArray());
                    }
                }

                using (Pen p = new Pen(drawColor, stroke.StrokeWidth))
                {
                    p.StartCap = LineCap.Round;
                    p.EndCap = LineCap.Round;
                    p.LineJoin = LineJoin.Round;
                    if (isCut)
                    {
                        p.DashPattern = new float[] { 4.0f, 2.8f };
                    }
                    else if (stroke.IsSelfIntersecting)
                    {
                        p.DashPattern = new float[] { 2.5f, 2.0f };
                    }
                    g.DrawLines(p, stroke.Points.ToArray());
                }

                // Nếu nét là nét đóng gần khép kín nhưng chưa nối khít điểm đầu cuối -> Vẽ nét đứt mảnh gợi ý khép kín
                if (stroke.IsClosed && !isCut && stroke.Points.Count > 2)
                {
                    PointF first = stroke.Points[0];
                    PointF last = stroke.Points[stroke.Points.Count - 1];
                    if (StrokeProcessor.Distance(first, last) > 3f)
                    {
                        using (Pen closeHint = new Pen(Color.FromArgb(140, drawColor), 1.8f))
                        {
                            closeHint.DashPattern = new float[] { 3f, 3f };
                            g.DrawLine(closeHint, last, first);
                        }
                    }
                }

                // Nếu là mẫu cắt: Vẽ mũi tên hướng phần cắt
                if (isCut && stroke.Points.Count >= 2)
                {
                    PointF mid = stroke.Points[stroke.Points.Count / 2];
                    PointF arrowTip = new PointF(
                        mid.X + stroke.CutRemoveNormal.X * 22f,
                        mid.Y + stroke.CutRemoveNormal.Y * 22f);
                    using (Pen arrPen = new Pen(Color.FromArgb(225, 29, 72), 2.0f))
                    {
                        arrPen.EndCap = LineCap.ArrowAnchor;
                        g.DrawLine(arrPen, mid, arrowTip);
                    }
                }

                // Điểm đầu nét & nhãn đánh số thứ tự (#1, #2...) + cảnh báo tự cắt nếu có
                PointF startPt = stroke.Points[0];
                using (SolidBrush dotBrush = new SolidBrush(drawColor))
                using (Pen whiteBorder = new Pen(Color.White, 1.5f))
                {
                    g.FillEllipse(dotBrush, startPt.X - 4.5f, startPt.Y - 4.5f, 9f, 9f);
                    g.DrawEllipse(whiteBorder, startPt.X - 4.5f, startPt.Y - 4.5f, 9f, 9f);
                }

                string badge = stroke.IsSelfIntersecting
                    ? $"{stroke.Label} (⚠ Tự cắt)"
                    : (stroke.IsClosed && !isCut ? $"{stroke.Label} (Kín)" : stroke.Label);
                DrawTinyBadge(g, new Point((int)startPt.X + 8, (int)startPt.Y - 18), badge,
                    stroke.IsSelfIntersecting ? Color.FromArgb(225, 29, 72) : Color.FromArgb(30, 58, 95));
            }

            // 2. Vẽ nét đang kéo trực tiếp bằng Chuột Trái
            if (activeDragStroke != null && activeDragStroke.Count >= 2)
            {
                if (activeCutPattern != TeddyCutPattern.Freehand)
                {
                    List<PointF> patternPoly = TeddyCutPatternGenerator.BuildPatternedCutPolyline(
                        activeDragStroke,
                        activeCutPattern,
                        cutAmp,
                        cutPeriods,
                        flipCut,
                        out PointF sp,
                        out PointF ep,
                        out Vector2 rn);

                    if (patternPoly.Count >= 2)
                    {
                        using (Pen guidePen = new Pen(Color.FromArgb(120, 100, 116, 139), 1.3f))
                        {
                            guidePen.DashPattern = new float[] { 4f, 4f };
                            g.DrawLine(guidePen, sp, ep);
                        }

                        Color cutCol = Color.FromArgb(225, 29, 72);
                        using (Pen glow = new Pen(Color.FromArgb(65, 239, 68, 68), 6.5f))
                        {
                            glow.StartCap = LineCap.Round;
                            glow.EndCap = LineCap.Round;
                            glow.LineJoin = LineJoin.Round;
                            g.DrawLines(glow, patternPoly.ToArray());
                        }
                        using (Pen cutPen = new Pen(cutCol, 2.8f))
                        {
                            cutPen.StartCap = LineCap.Round;
                            cutPen.EndCap = LineCap.Round;
                            cutPen.LineJoin = LineJoin.Round;
                            cutPen.DashPattern = new float[] { 4.0f, 2.8f };
                            g.DrawLines(cutPen, patternPoly.ToArray());
                        }
                    }
                }
                else
                {
                    bool liveSelfIntersect = activeDragStroke.Count >= 6 && StrokeProcessor.IsSelfIntersecting(activeDragStroke, false);
                    Color liveCol = liveSelfIntersect ? Color.FromArgb(225, 29, 72) : activeColor;
                    using (Pen livePen = new Pen(liveCol, 3.0f))
                    {
                        livePen.StartCap = LineCap.Round;
                        livePen.EndCap = LineCap.Round;
                        livePen.LineJoin = LineJoin.Round;
                        PointF[] arr = new PointF[activeDragStroke.Count];
                        for (int i = 0; i < activeDragStroke.Count; i++) arr[i] = activeDragStroke[i];
                        g.DrawLines(livePen, arr);
                    }

                    PointF s0 = activeDragStroke[0];
                    using (SolidBrush sb = new SolidBrush(liveCol))
                        g.FillEllipse(sb, s0.X - 4f, s0.Y - 4f, 8f, 8f);

                    if (liveSelfIntersect)
                    {
                        PointF last = activeDragStroke[activeDragStroke.Count - 1];
                        DrawTinyBadge(g, new Point((int)last.X + 10, (int)last.Y - 22), "⚠ Nét tự cắt nhau!", Color.FromArgb(225, 29, 72));
                    }
                }
            }

            // 3. Nếu đang dùng Tẩy 2D, vẽ vòng tròn đầu tẩy theo con trỏ chuột
            if (toolMode == Sketch2DToolMode.EraseStroke && isMouseInside)
            {
                using (Pen eraserPen = new Pen(Color.FromArgb(225, 29, 72), 1.6f))
                using (SolidBrush eraserFill = new SolidBrush(Color.FromArgb(35, 225, 29, 72)))
                {
                    eraserPen.DashPattern = new float[] { 3f, 2f };
                    RectangleF erRect = new RectangleF(mousePos.X - 16f, mousePos.Y - 16f, 32f, 32f);
                    g.FillEllipse(eraserFill, erRect);
                    g.DrawEllipse(eraserPen, erRect);
                }
            }

            g.SmoothingMode = oldMode;
        }

        private static void DrawStrokeBoundingBox(Graphics g, List<PointF> pts)
        {
            float minX = float.MaxValue, minY = float.MaxValue;
            float maxX = float.MinValue, maxY = float.MinValue;
            foreach (var p in pts)
            {
                if (p.X < minX) minX = p.X;
                if (p.Y < minY) minY = p.Y;
                if (p.X > maxX) maxX = p.X;
                if (p.Y > maxY) maxY = p.Y;
            }
            float pad = 7f;
            using (Pen boxPen = new Pen(Color.FromArgb(6, 182, 212), 1.3f))
            {
                boxPen.DashPattern = new float[] { 4f, 3f };
                g.DrawRectangle(boxPen, minX - pad, minY - pad, (maxX - minX) + pad * 2f, (maxY - minY) + pad * 2f);
            }
        }

        private static void DrawTinyBadge(Graphics g, Point pos, string text, Color textColor)
        {
            Size sz = TextRenderer.MeasureText(text, UITheme.FontSmallBold);
            Rectangle r = new Rectangle(pos.X, pos.Y, sz.Width + 8, 17);
            using (GraphicsPath gp = UITheme.CreateRoundedRect(r, 4))
            using (SolidBrush bg = new SolidBrush(Color.FromArgb(232, 255, 255, 255)))
            using (Pen bd = new Pen(Color.FromArgb(140, textColor), 1f))
            {
                g.FillPath(bg, gp);
                g.DrawPath(bd, gp);
            }
            TextRenderer.DrawText(g, text, UITheme.FontSmallBold, r, textColor,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }

        private static float MinDistanceToStroke(PointF pt, List<PointF> pts, bool closed)
        {
            if (pts == null || pts.Count == 0) return float.MaxValue;
            if (pts.Count == 1) return StrokeProcessor.Distance(pt, pts[0]);

            float minDist = float.MaxValue;
            for (int i = 0; i < pts.Count - 1; i++)
            {
                float d = DistanceToSegment(pt, pts[i], pts[i + 1]);
                if (d < minDist) minDist = d;
            }
            if (closed && pts.Count > 2)
            {
                float d = DistanceToSegment(pt, pts[pts.Count - 1], pts[0]);
                if (d < minDist) minDist = d;
            }
            return minDist;
        }

        private static float DistanceToSegment(PointF pt, PointF a, PointF b)
        {
            float dx = b.X - a.X;
            float dy = b.Y - a.Y;
            float lenSq = dx * dx + dy * dy;
            if (lenSq < 1e-5f) return StrokeProcessor.Distance(pt, a);
            float t = Math.Clamp(((pt.X - a.X) * dx + (pt.Y - a.Y) * dy) / lenSq, 0f, 1f);
            return StrokeProcessor.Distance(pt, new PointF(a.X + t * dx, a.Y + t * dy));
        }

        private static List<PointF> Smooth2DPolyline(IReadOnlyList<PointF> pts, int iterations)
        {
            if (pts == null || pts.Count <= 3)
                return pts == null ? new List<PointF>() : new List<PointF>(pts);

            var curr = new List<PointF>(pts);
            for (int iter = 0; iter < iterations; iter++)
            {
                var next = new List<PointF>(curr.Count);
                next.Add(curr[0]);
                for (int i = 1; i < curr.Count - 1; i++)
                {
                    float x = 0.25f * curr[i - 1].X + 0.5f * curr[i].X + 0.25f * curr[i + 1].X;
                    float y = 0.25f * curr[i - 1].Y + 0.5f * curr[i].Y + 0.25f * curr[i + 1].Y;
                    next.Add(new PointF(x, y));
                }
                next.Add(curr[curr.Count - 1]);
                curr = next;
            }
            return curr;
        }
    }
}
