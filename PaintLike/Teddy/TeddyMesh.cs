using System;
using System.Collections.Generic;
using System.Drawing;
using System.Numerics;

namespace PaintLike.Teddy
{
    
    /// Phân loại tam giác trong thuật toán Chordal Axis (Mục 5.1 - Hình 13b):
    /// - Terminal (T): Có 2 cạnh thuộc biên ngoài (External), 1 cạnh trong (Internal).
    /// - Sleeve (S): Có 1 cạnh thuộc biên ngoài, 2 cạnh trong.
    /// - Junction (J): Không có cạnh nào thuộc biên ngoài (cả 3 đều là cạnh trong).
   
    public enum TriangleCategory
    {
        Junction = 0,
        Sleeve = 1,
        Terminal = 2
    }

    
    /// Mặt tam giác 3D lưu chỉ số 3 đỉnh, pháp tuyến mặt và thông tin tam giác kề.
   
    public class TeddyTriangle
    {
        public int V0;
        public int V1;
        public int V2;
        public Vector3 FaceNormal;
        public TriangleCategory Category;
        public Color? CustomColor = null;
        public bool IsCutCap = false;

        
        /// Chỉ số 3 tam giác kề qua cạnh (V0-V1), (V1-V2), (V2-V0). Giá trị -1 nếu là cạnh biên hở.
       
        public int[] Neighbors = new int[] { -1, -1, -1 };

        public TeddyTriangle(int v0, int v1, int v2, TriangleCategory category = TriangleCategory.Junction, Color? customColor = null, bool isCutCap = false)
        {
            V0 = v0;
            V1 = v1;
            V2 = v2;
            Category = category;
            CustomColor = customColor;
            IsCutCap = isCutCap;
            FaceNormal = Vector3.UnitZ;
        }

        public TeddyTriangle Clone()
        {
            var copy = new TeddyTriangle(V0, V1, V2, Category, CustomColor, IsCutCap)
            {
                FaceNormal = this.FaceNormal
            };
            Array.Copy(this.Neighbors, copy.Neighbors, 3);
            return copy;
        }
    }

    
    /// Cạnh của lưới đa giác, dùng để tra cứu kề (Connectivity) và phát hiện đường viền Silhouette (Pen-and-Ink NPR).
   
    public struct TeddyEdge
    {
        public int A;
        public int B;
        public int TriLeft;
        public int TriRight;

        public TeddyEdge(int a, int b, int triLeft, int triRight = -1)
        {
            if (a < b)
            {
                A = a;
                B = b;
            }
            else
            {
                A = b;
                B = a;
            }
            TriLeft = triLeft;
            TriRight = triRight;
        }
    }

    
    /// Nét vẽ 3D bám trên bề mặt mô hình (Mục 4.3 & 5.2 - Surface Lines) hoặc vòng cơ sở đùn khối (Base Ring).
   
    public class TeddySurfaceLine
    {
        public List<Vector3> Points { get; set; } = new List<Vector3>();
        public Color StrokeColor { get; set; } = Color.FromArgb(30, 41, 59);
        public float StrokeWidth { get; set; } = 2.6f;
        public bool IsClosedRing { get; set; } = false;
        public bool IsDashed { get; set; } = false;

        public TeddySurfaceLine Clone()
        {
            return new TeddySurfaceLine
            {
                Points = new List<Vector3>(this.Points),
                StrokeColor = this.StrokeColor,
                StrokeWidth = this.StrokeWidth,
                IsClosedRing = this.IsClosedRing,
                IsDashed = this.IsDashed
            };
        }
    }

    
    /// [TV1-01] Cấu trúc dữ liệu Lưới 3D trung tâm (Polygonal Mesh - Mục 5 bài báo Teddy SIGGRAPH '99).
    /// Dùng chung cho cả 3 thành viên: Tạo khối (TV1), Biến đổi 3D (TV2), và Kết xuất/Camera (TV3).
   
    public class TeddyMesh
    {
        public List<Vector3> Vertices { get; private set; } = new List<Vector3>();
        public List<Vector3> VertexNormals { get; private set; } = new List<Vector3>();
        public List<TeddyTriangle> Triangles { get; private set; } = new List<TeddyTriangle>();
        public List<TeddyEdge> Edges { get; private set; } = new List<TeddyEdge>();

        // Dữ liệu trục xương sống (Chordal Axis / Spine) để hiển thị minh họa thuật toán Mục 5.1
        public List<Vector3> SpineVertices { get; private set; } = new List<Vector3>();
        public List<(int A, int B)> SpineEdges { get; private set; } = new List<(int A, int B)>();

        // Các nét vẽ trên bề mặt (Mục 4.3 & 5.2)
        public List<TeddySurfaceLine> SurfaceLines { get; private set; } = new List<TeddySurfaceLine>();

        // Vòng chọn màu đỏ khi vào chế độ Extrusion Mode (Mục 4.4 & 5.3)
        public TeddySurfaceLine? ActiveBaseRing { get; set; } = null;

        // Các đường viền đánh dấu vị trí thiết diện vết cắt 3D (dùng để hiển thị/ẩn vị trí bị cắt)
        public List<TeddySurfaceLine> CutSectionRings { get; private set; } = new List<TeddySurfaceLine>();

        // Đánh dấu đây là phần mảnh bị cắt rời ra từ một vật thể 3D (có thể Hiện / Làm mờ Ghost / Ẩn để nhìn vào mặt cắt)
        public bool IsCutOffPiece { get; set; } = false;

        // Dữ liệu trực quan hóa từng bước thuật toán Mục 5.1 (Hình 13, 14, 15)
        public TeddyAlgorithmDebugInfo? DebugInfo { get; set; } = null;

        // Định danh nhóm khối (mảnh cắt/đùn gắn với cùng vật thể gốc) & hướng trục riêng của hình 3D
        public Guid GroupId { get; set; } = Guid.NewGuid();
        public Quaternion LocalRotation { get; set; } = Quaternion.Identity;

        // Metadata phục vụ chuyển đổi ngược từ trạng thái 3D về phác thảo 2D (3D -> 2D)
        public string? SourcePresetKey { get; set; } = null;
        public bool HasTopologyModified { get; set; } = false;
        public bool HasUserRotated { get; set; } = false;

        // Màu sắc chủ đạo của mô hình
        public Color BaseColor { get; set; } = Color.FromArgb(244, 162, 97); // Warm clay / plush orange

        public bool IsEmpty => Vertices.Count == 0 || Triangles.Count == 0;

        public void Clear()
        {
            Vertices.Clear();
            VertexNormals.Clear();
            Triangles.Clear();
            Edges.Clear();
            SpineVertices.Clear();
            SpineEdges.Clear();
            SurfaceLines.Clear();
            CutSectionRings.Clear();
            ActiveBaseRing = null;
            IsCutOffPiece = false;
            SourcePresetKey = null;
            HasTopologyModified = false;
            HasUserRotated = false;
            DebugInfo = null;
        }

        public TeddyMesh Clone()
        {
            TeddyMesh copy = new TeddyMesh
            {
                GroupId = this.GroupId,
                LocalRotation = this.LocalRotation,
                BaseColor = this.BaseColor,
                IsCutOffPiece = this.IsCutOffPiece,
                SourcePresetKey = this.SourcePresetKey,
                HasTopologyModified = this.HasTopologyModified,
                HasUserRotated = this.HasUserRotated
            };
            copy.Vertices.AddRange(this.Vertices);
            copy.VertexNormals.AddRange(this.VertexNormals);
            foreach (var tri in this.Triangles)
                copy.Triangles.Add(tri.Clone());
            copy.Edges.AddRange(this.Edges);
            copy.SpineVertices.AddRange(this.SpineVertices);
            copy.SpineEdges.AddRange(this.SpineEdges);
            foreach (var sl in this.SurfaceLines)
                copy.SurfaceLines.Add(sl.Clone());
            foreach (var cr in this.CutSectionRings)
                copy.CutSectionRings.Add(cr.Clone());
            if (this.ActiveBaseRing != null)
                copy.ActiveBaseRing = this.ActiveBaseRing.Clone();
            if (this.DebugInfo != null)
                copy.DebugInfo = this.DebugInfo.Clone();
            return copy;
        }

        
        /// Tính toán lại pháp tuyến mặt (FaceNormals) và pháp tuyến đỉnh (VertexNormals) mượt.
       
        public void RecalculateNormals()
        {
            VertexNormals.Clear();
            for (int i = 0; i < Vertices.Count; i++)
            {
                VertexNormals.Add(Vector3.Zero);
            }

            foreach (var tri in Triangles)
            {
                if (tri.V0 < 0 || tri.V0 >= Vertices.Count ||
                    tri.V1 < 0 || tri.V1 >= Vertices.Count ||
                    tri.V2 < 0 || tri.V2 >= Vertices.Count)
                    continue;

                Vector3 p0 = Vertices[tri.V0];
                Vector3 p1 = Vertices[tri.V1];
                Vector3 p2 = Vertices[tri.V2];

                Vector3 cross = Vector3.Cross(p1 - p0, p2 - p0);
                float len = cross.Length();
                if (len > 1e-7f)
                {
                    tri.FaceNormal = cross / len;
                }
                else
                {
                    tri.FaceNormal = Vector3.UnitZ;
                }

                // Cộng dồn pháp tuyến có trọng số diện tích cho các đỉnh
                VertexNormals[tri.V0] += cross;
                VertexNormals[tri.V1] += cross;
                VertexNormals[tri.V2] += cross;
            }

            for (int i = 0; i < VertexNormals.Count; i++)
            {
                float len = VertexNormals[i].Length();
                if (len > 1e-7f)
                    VertexNormals[i] /= len;
                else
                    VertexNormals[i] = Vector3.UnitZ;
            }
        }

        
        /// Xây dựng bảng tra cứu cạnh (Edges) và danh sách tam giác kề (Neighbors) cho toàn bộ lưới.
       
        public void BuildConnectivity()
        {
            Edges.Clear();
            var edgeMap = new Dictionary<(int, int), int>();

            for (int tIdx = 0; tIdx < Triangles.Count; tIdx++)
            {
                var tri = Triangles[tIdx];
                tri.Neighbors[0] = -1;
                tri.Neighbors[1] = -1;
                tri.Neighbors[2] = -1;

                int[] verts = new int[] { tri.V0, tri.V1, tri.V2 };
                for (int e = 0; e < 3; e++)
                {
                    int a = verts[e];
                    int b = verts[(e + 1) % 3];
                    var key = a < b ? (a, b) : (b, a);

                    if (!edgeMap.TryGetValue(key, out int edgeIndex))
                    {
                        edgeIndex = Edges.Count;
                        Edges.Add(new TeddyEdge(key.Item1, key.Item2, tIdx, -1));
                        edgeMap[key] = edgeIndex;
                    }
                    else
                    {
                        TeddyEdge existing = Edges[edgeIndex];
                        if (existing.TriRight == -1 && existing.TriLeft != tIdx)
                        {
                            existing.TriRight = tIdx;
                            Edges[edgeIndex] = existing;

                            // Cập nhật liên kết kề 2 chiều giữa 2 tam giác
                            int otherTriIdx = existing.TriLeft;
                            Triangles[tIdx].Neighbors[e] = otherTriIdx;

                            var otherTri = Triangles[otherTriIdx];
                            int[] otherVerts = new int[] { otherTri.V0, otherTri.V1, otherTri.V2 };
                            for (int oe = 0; oe < 3; oe++)
                            {
                                int oa = otherVerts[oe];
                                int ob = otherVerts[(oe + 1) % 3];
                                var oKey = oa < ob ? (oa, ob) : (ob, oa);
                                if (oKey == key)
                                {
                                    otherTri.Neighbors[oe] = tIdx;
                                    break;
                                }
                            }
                        }
                    }
                }
            }
        }

        
        /// Làm mịn lưới Taubin / Laplacian (không làm co rút thể tích mô hình - Mục 5.1 & 5.5).
       
        public void SmoothMesh(int iterations = 2, float lambda = 0.42f, float mu = -0.44f, HashSet<int>? lockedVertices = null)
        {
            if (Vertices.Count == 0 || Triangles.Count == 0) return;

            var neighbors = new List<int>[Vertices.Count];
            for (int i = 0; i < Vertices.Count; i++)
                neighbors[i] = new List<int>();

            foreach (var tri in Triangles)
            {
                AddUniqueNeighbor(neighbors[tri.V0], tri.V1);
                AddUniqueNeighbor(neighbors[tri.V0], tri.V2);
                AddUniqueNeighbor(neighbors[tri.V1], tri.V0);
                AddUniqueNeighbor(neighbors[tri.V1], tri.V2);
                AddUniqueNeighbor(neighbors[tri.V2], tri.V0);
                AddUniqueNeighbor(neighbors[tri.V2], tri.V1);
            }

            Vector3[] temp = new Vector3[Vertices.Count];
            for (int iter = 0; iter < iterations; iter++)
            {
                // Bước 1: Co nhẹ (Lambda > 0)
                ApplyLaplacianStep(neighbors, temp, lambda, lockedVertices);
                // Bước 2: Giãn nhẹ (Mu < 0) để giữ nguyên độ phồng của thú bông
                ApplyLaplacianStep(neighbors, temp, mu, lockedVertices);
            }

            RecalculateNormals();
        }

        private void ApplyLaplacianStep(List<int>[] neighbors, Vector3[] temp, float factor, HashSet<int>? lockedVertices)
        {
            for (int i = 0; i < Vertices.Count; i++)
            {
                if (lockedVertices != null && lockedVertices.Contains(i))
                {
                    temp[i] = Vertices[i];
                    continue;
                }

                var nList = neighbors[i];
                if (nList.Count == 0)
                {
                    temp[i] = Vertices[i];
                    continue;
                }

                Vector3 avg = Vector3.Zero;
                for (int j = 0; j < nList.Count; j++)
                    avg += Vertices[nList[j]];
                avg /= nList.Count;

                temp[i] = Vertices[i] + factor * (avg - Vertices[i]);
            }

            for (int i = 0; i < Vertices.Count; i++)
                Vertices[i] = temp[i];
        }

        private static void AddUniqueNeighbor(List<int> list, int v)
        {
            if (!list.Contains(v)) list.Add(v);
        }

        
        /// Tịnh tiến toàn bộ hình khối 3D (đỉnh, spine, nét bề mặt, đường cắt và dữ liệu minh họa) sang vị trí tọa độ mới.
       
        public void Translate(Vector3 deltaWorld)
        {
            if (deltaWorld.LengthSquared() < 1e-9f) return;

            TransformAllPositions(p => p + deltaWorld);
            if (DebugInfo != null)
            {
                DebugInfo.TranslationOffset3D += deltaWorld;
            }
        }

        
        /// Xoay độc lập hình khối 3D này quanh tâm pivotWorld và cập nhật hướng trục riêng LocalRotation.
       
        public void RotateAroundPivot(Quaternion deltaWorldRot, Vector3 pivotWorld)
        {
            Quaternion normDelta = Quaternion.Normalize(deltaWorldRot);
            LocalRotation = Quaternion.Normalize(normDelta * LocalRotation);

            TransformAllPositions(p => pivotWorld + Vector3.Transform(p - pivotWorld, normDelta));
            RecalculateNormals();
        }

        
        /// Đưa hướng trục riêng LocalRotation của khối 3D về góc targetLocalRot quanh tâm pivotWorld.
       
        public void SetLocalRotationAroundPivot(Quaternion targetLocalRot, Vector3 pivotWorld)
        {
            Quaternion targetNorm = Quaternion.Normalize(targetLocalRot);
            Quaternion delta = Quaternion.Normalize(targetNorm * Quaternion.Conjugate(LocalRotation));
            RotateAroundPivot(delta, pivotWorld);
            LocalRotation = targetNorm;
        }

        private void TransformAllPositions(Func<Vector3, Vector3> transformPoint)
        {
            for (int i = 0; i < Vertices.Count; i++)
                Vertices[i] = transformPoint(Vertices[i]);

            for (int i = 0; i < SpineVertices.Count; i++)
                SpineVertices[i] = transformPoint(SpineVertices[i]);

            foreach (var sl in SurfaceLines)
            {
                for (int i = 0; i < sl.Points.Count; i++)
                    sl.Points[i] = transformPoint(sl.Points[i]);
            }

            foreach (var cr in CutSectionRings)
            {
                for (int i = 0; i < cr.Points.Count; i++)
                    cr.Points[i] = transformPoint(cr.Points[i]);
            }

            if (ActiveBaseRing != null)
            {
                for (int i = 0; i < ActiveBaseRing.Points.Count; i++)
                    ActiveBaseRing.Points[i] = transformPoint(ActiveBaseRing.Points[i]);
            }

            if (DebugInfo != null)
            {
                for (int i = 0; i < DebugInfo.BoundaryPolygon3D.Count; i++)
                    DebugInfo.BoundaryPolygon3D[i] = transformPoint(DebugInfo.BoundaryPolygon3D[i]);

                foreach (var rib in DebugInfo.QuarterOvalRibs3D)
                {
                    for (int i = 0; i < rib.Length; i++)
                        rib[i] = transformPoint(rib[i]);
                }

                for (int i = 0; i < DebugInfo.ElevatedSpineTop3D.Count; i++)
                {
                    var seg = DebugInfo.ElevatedSpineTop3D[i];
                    DebugInfo.ElevatedSpineTop3D[i] = (transformPoint(seg.A), transformPoint(seg.B));
                }

                for (int i = 0; i < DebugInfo.ElevatedSpineBottom3D.Count; i++)
                {
                    var seg = DebugInfo.ElevatedSpineBottom3D[i];
                    DebugInfo.ElevatedSpineBottom3D[i] = (transformPoint(seg.A), transformPoint(seg.B));
                }

                for (int i = 0; i < DebugInfo.ExtrudeBaseRing3D.Count; i++)
                    DebugInfo.ExtrudeBaseRing3D[i] = transformPoint(DebugInfo.ExtrudeBaseRing3D[i]);

                for (int i = 0; i < DebugInfo.ExtrudeStroke3D.Count; i++)
                    DebugInfo.ExtrudeStroke3D[i] = transformPoint(DebugInfo.ExtrudeStroke3D[i]);

                for (int i = 0; i < DebugInfo.ExtrudePointerRungs3D.Count; i++)
                {
                    var rung = DebugInfo.ExtrudePointerRungs3D[i];
                    DebugInfo.ExtrudePointerRungs3D[i] = (transformPoint(rung.LeftPt), transformPoint(rung.RightPt));
                }

                foreach (var ring in DebugInfo.ExtrudeSweepRings3D)
                {
                    for (int i = 0; i < ring.Length; i++)
                        ring[i] = transformPoint(ring[i]);
                }

                for (int i = 0; i < DebugInfo.SmoothHoleBoundary3D.Count; i++)
                    DebugInfo.SmoothHoleBoundary3D[i] = transformPoint(DebugInfo.SmoothHoleBoundary3D[i]);

                for (int i = 0; i < DebugInfo.SmoothSteinerTriangles3D.Count; i++)
                {
                    var st = DebugInfo.SmoothSteinerTriangles3D[i];
                    DebugInfo.SmoothSteinerTriangles3D[i] = (transformPoint(st.A), transformPoint(st.B), transformPoint(st.C));
                }

                foreach (var arch in DebugInfo.SmoothBezierArches3D)
                {
                    for (int i = 0; i < arch.Length; i++)
                        arch[i] = transformPoint(arch[i]);
                }
            }
        }

        
        /// [TV1-09] Báo cáo kiểm định cấu trúc đa tạp kín (Watertight Manifold) và đặc trưng Euler-Poincaré χ = V - E + F.
       
        public struct ManifoldValidationReport
        {
            public int VertexCount;
            public int EdgeCount;
            public int FaceCount;
            public int BoundaryEdgeCount;
            public int NonManifoldEdgeCount;
            public int EulerCharacteristic;
            public bool IsClosedWatertightManifold;
        }

        
        /// [TV1-09] Kiểm định tính đa tạp kín và công thức Euler-Poincaré (V - E + F = 2 cho lưới cầu đơn thông kín).
       
        public ManifoldValidationReport ValidateManifoldAndEuler()
        {
            var usedVerts = new HashSet<int>();
            var edgeFaceCount = new Dictionary<(int, int), int>();
            int validFaces = 0;

            foreach (var tri in Triangles)
            {
                if (tri.V0 < 0 || tri.V0 >= Vertices.Count ||
                    tri.V1 < 0 || tri.V1 >= Vertices.Count ||
                    tri.V2 < 0 || tri.V2 >= Vertices.Count ||
                    tri.V0 == tri.V1 || tri.V1 == tri.V2 || tri.V2 == tri.V0)
                    continue;

                validFaces++;
                usedVerts.Add(tri.V0);
                usedVerts.Add(tri.V1);
                usedVerts.Add(tri.V2);

                int[] v = { tri.V0, tri.V1, tri.V2 };
                for (int e = 0; e < 3; e++)
                {
                    int a = v[e];
                    int b = v[(e + 1) % 3];
                    var key = a < b ? (a, b) : (b, a);
                    edgeFaceCount[key] = edgeFaceCount.TryGetValue(key, out int c) ? c + 1 : 1;
                }
            }

            int boundary = 0;
            int nonManifold = 0;
            foreach (var kv in edgeFaceCount)
            {
                if (kv.Value == 1) boundary++;
                else if (kv.Value > 2) nonManifold++;
            }

            int vCount = usedVerts.Count;
            int eCount = edgeFaceCount.Count;
            return new ManifoldValidationReport
            {
                VertexCount = vCount,
                EdgeCount = eCount,
                FaceCount = validFaces,
                BoundaryEdgeCount = boundary,
                NonManifoldEdgeCount = nonManifold,
                EulerCharacteristic = vCount - eCount + validFaces,
                IsClosedWatertightManifold = validFaces >= 4 && boundary == 0 && nonManifold == 0
            };
        }

        
        /// [TV1-09 / TV3-09] Tính thống kê góc tam giác 3D (góc nhỏ nhất toàn lưới & trung bình góc nhỏ nhất từng tam giác).
       
        public void ComputeTriangleAngleStats(out float minAngleDegrees, out float avgMinAngleDegrees)
        {
            minAngleDegrees = 180f;
            avgMinAngleDegrees = 0f;
            int count = 0;
            float sumMin = 0f;

            foreach (var tri in Triangles)
            {
                if (tri.V0 < 0 || tri.V0 >= Vertices.Count ||
                    tri.V1 < 0 || tri.V1 >= Vertices.Count ||
                    tri.V2 < 0 || tri.V2 >= Vertices.Count)
                    continue;

                Vector3 p0 = Vertices[tri.V0];
                Vector3 p1 = Vertices[tri.V1];
                Vector3 p2 = Vertices[tri.V2];

                float a0 = TriAngleDeg(p0, p1, p2);
                float a1 = TriAngleDeg(p1, p2, p0);
                float a2 = TriAngleDeg(p2, p0, p1);
                float triMin = MathF.Min(a0, MathF.Min(a1, a2));

                if (triMin < minAngleDegrees) minAngleDegrees = triMin;
                sumMin += triMin;
                count++;
            }

            if (count == 0)
            {
                minAngleDegrees = 0f;
                avgMinAngleDegrees = 0f;
            }
            else
            {
                avgMinAngleDegrees = sumMin / count;
            }
        }

        private static float TriAngleDeg(Vector3 v, Vector3 a, Vector3 b)
        {
            Vector3 da = a - v;
            Vector3 db = b - v;
            float la = da.Length();
            float lb = db.Length();
            if (la < 1e-6f || lb < 1e-6f) return 0f;
            float cos = Math.Clamp(Vector3.Dot(da, db) / (la * lb), -1f, 1f);
            return MathF.Acos(cos) * (180f / MathF.PI);
        }

        // =========================================================================
        // CÁC KHỐI CƠ BẢN DÙNG CHO GIAI ĐOẠN 1 (MỤC 4.2 BÀI BÁO: SPHERE & CUBE)
        // =========================================================================

        
        /// Tạo khối Cầu (Sphere) chuẩn với lưới tam giác đều (Mục 4.2).
       
        public static TeddyMesh CreateSphere(float radius = 140f, int slices = 28, int stacks = 18)
        {
            TeddyMesh mesh = new TeddyMesh
            {
                BaseColor = Color.FromArgb(244, 162, 97)
            };

            // Đỉnh cực Bắc
            mesh.Vertices.Add(new Vector3(0, radius, 0));

            for (int i = 1; i < stacks; i++)
            {
                float phi = MathF.PI * i / stacks;
                float y = radius * MathF.Cos(phi);
                float r = radius * MathF.Sin(phi);

                for (int j = 0; j < slices; j++)
                {
                    float theta = 2f * MathF.PI * j / slices;
                    float x = r * MathF.Cos(theta);
                    float z = r * MathF.Sin(theta);
                    mesh.Vertices.Add(new Vector3(x, y, z));
                }
            }

            // Đỉnh cực Nam
            mesh.Vertices.Add(new Vector3(0, -radius, 0));
            int southPoleIdx = mesh.Vertices.Count - 1;

            // Nắp cực Bắc
            for (int j = 0; j < slices; j++)
            {
                int next = (j + 1) % slices;
                mesh.Triangles.Add(new TeddyTriangle(0, 1 + next, 1 + j));
            }

            // Các dải giữa
            for (int i = 0; i < stacks - 2; i++)
            {
                int rowStart = 1 + i * slices;
                int nextRowStart = 1 + (i + 1) * slices;
                for (int j = 0; j < slices; j++)
                {
                    int next = (j + 1) % slices;
                    int a = rowStart + j;
                    int b = rowStart + next;
                    int c = nextRowStart + next;
                    int d = nextRowStart + j;

                    mesh.Triangles.Add(new TeddyTriangle(a, b, c));
                    mesh.Triangles.Add(new TeddyTriangle(a, c, d));
                }
            }

            // Nắp cực Nam
            int lastRingStart = 1 + (stacks - 2) * slices;
            for (int j = 0; j < slices; j++)
            {
                int next = (j + 1) % slices;
                mesh.Triangles.Add(new TeddyTriangle(southPoleIdx, lastRingStart + j, lastRingStart + next));
            }

            // Bổ sung Trục Xương Sống 3D tâm cầu (O nối ra 6 cực ±X, ±Y, ±Z) cho chế độ [Lưới + Spine]
            AddOrthogonalCenterSpine(mesh, radius);

            mesh.BuildConnectivity();
            mesh.RecalculateNormals();
            return mesh;
        }

        private static void AddOrthogonalCenterSpine(TeddyMesh mesh, float extent)
        {
            mesh.SpineVertices.Clear();
            mesh.SpineEdges.Clear();
            mesh.SpineVertices.Add(Vector3.Zero);               // 0: Tâm O
            mesh.SpineVertices.Add(new Vector3(extent, 0f, 0f));  // 1: +X
            mesh.SpineVertices.Add(new Vector3(-extent, 0f, 0f)); // 2: -X
            mesh.SpineVertices.Add(new Vector3(0f, extent, 0f));  // 3: +Y
            mesh.SpineVertices.Add(new Vector3(0f, -extent, 0f)); // 4: -Y
            mesh.SpineVertices.Add(new Vector3(0f, 0f, extent));  // 5: +Z
            mesh.SpineVertices.Add(new Vector3(0f, 0f, -extent)); // 6: -Z

            for (int k = 1; k <= 6; k++)
            {
                mesh.SpineEdges.Add((0, k));
            }
        }

        
        /// Tạo khối Lập phương chia lưới mịn bo nhẹ (Subdivided Cube - Mục 4.2).
       
        public static TeddyMesh CreateCube(float halfSize = 110f, int subdivisions = 6)
        {
            TeddyMesh mesh = new TeddyMesh
            {
                BaseColor = Color.FromArgb(99, 179, 237)
            };

            var vertMap = new Dictionary<(int, int, int), int>();

            int GetOrAddVertex(int gx, int gy, int gz)
            {
                var key = (gx, gy, gz);
                if (vertMap.TryGetValue(key, out int idx))
                    return idx;

                float fx = -halfSize + (2f * halfSize * gx / subdivisions);
                float fy = -halfSize + (2f * halfSize * gy / subdivisions);
                float fz = -halfSize + (2f * halfSize * gz / subdivisions);

                idx = mesh.Vertices.Count;
                mesh.Vertices.Add(new Vector3(fx, fy, fz));
                vertMap[key] = idx;
                return idx;
            }

            void AddFaceGrid(Func<int, int, (int, int, int)> coordFunc, bool flipWinding)
            {
                for (int u = 0; u < subdivisions; u++)
                {
                    for (int v = 0; v < subdivisions; v++)
                    {
                        var c00 = coordFunc(u, v);
                        var c10 = coordFunc(u + 1, v);
                        var c11 = coordFunc(u + 1, v + 1);
                        var c01 = coordFunc(u, v + 1);

                        int i00 = GetOrAddVertex(c00.Item1, c00.Item2, c00.Item3);
                        int i10 = GetOrAddVertex(c10.Item1, c10.Item2, c10.Item3);
                        int i11 = GetOrAddVertex(c11.Item1, c11.Item2, c11.Item3);
                        int i01 = GetOrAddVertex(c01.Item1, c01.Item2, c01.Item3);

                        if (!flipWinding)
                        {
                            mesh.Triangles.Add(new TeddyTriangle(i00, i10, i11));
                            mesh.Triangles.Add(new TeddyTriangle(i00, i11, i01));
                        }
                        else
                        {
                            mesh.Triangles.Add(new TeddyTriangle(i00, i11, i10));
                            mesh.Triangles.Add(new TeddyTriangle(i00, i01, i11));
                        }
                    }
                }
            }

            int N = subdivisions;
            AddFaceGrid((u, v) => (u, v, N), false); // Mặt trước (+Z)
            AddFaceGrid((u, v) => (u, v, 0), true);  // Mặt sau (-Z)
            AddFaceGrid((u, v) => (N, u, v), false); // Mặt phải (+X)
            AddFaceGrid((u, v) => (0, u, v), true);  // Mặt trái (-X)
            AddFaceGrid((u, v) => (u, N, v), true);  // Mặt trên (+Y)
            AddFaceGrid((u, v) => (u, 0, v), false); // Mặt dưới (-Y)

            // Bổ sung Trục Xương Sống 3D nối tâm O tới 6 tâm mặt (±X, ±Y, ±Z) cho chế độ [Lưới + Spine]
            AddOrthogonalCenterSpine(mesh, halfSize);

            mesh.BuildConnectivity();
            mesh.RecalculateNormals();
            return mesh;
        }

        /// <summary>
        /// Tạo Khối Chóp Đều 3D (Pyramid) cho hình mẫu Tam Giác (đa tạp kín χ = 2, 8 cạnh khung chính sắc nét).
        /// </summary>
        public static TeddyMesh CreatePyramid(float halfWidth = 115f, float halfHeight = 105f, int subdivisions = 6)
        {
            TeddyMesh mesh = new TeddyMesh
            {
                BaseColor = Color.FromArgb(16, 185, 129)
            };

            var weldMap = new Dictionary<(int, int, int), int>();
            int GetOrAddWelded(Vector3 p)
            {
                var key = ((int)MathF.Round(p.X * 64f), (int)MathF.Round(p.Y * 64f), (int)MathF.Round(p.Z * 64f));
                if (weldMap.TryGetValue(key, out int idx)) return idx;
                idx = mesh.Vertices.Count;
                mesh.Vertices.Add(p);
                weldMap[key] = idx;
                return idx;
            }

            void AddSubdividedTriFace(Vector3 a, Vector3 b, Vector3 c, int n)
            {
                int[,] grid = new int[n + 1, n + 1];
                for (int i = 0; i <= n; i++)
                {
                    for (int j = 0; j <= i; j++)
                    {
                        float wa = (n - i) / (float)n;
                        float wb = (i - j) / (float)n;
                        float wc = j / (float)n;
                        grid[i, j] = GetOrAddWelded(a * wa + b * wb + c * wc);
                    }
                }

                for (int i = 0; i < n; i++)
                {
                    for (int j = 0; j <= i; j++)
                    {
                        mesh.Triangles.Add(new TeddyTriangle(grid[i, j], grid[i + 1, j], grid[i + 1, j + 1]));
                        if (j < i)
                        {
                            mesh.Triangles.Add(new TeddyTriangle(grid[i, j], grid[i + 1, j + 1], grid[i, j + 1]));
                        }
                    }
                }
            }

            Vector3 apex = new Vector3(0f, halfHeight, 0f);
            Vector3 bFL = new Vector3(-halfWidth, -halfHeight, halfWidth);
            Vector3 bFR = new Vector3(halfWidth, -halfHeight, halfWidth);
            Vector3 bBR = new Vector3(halfWidth, -halfHeight, -halfWidth);
            Vector3 bBL = new Vector3(-halfWidth, -halfHeight, -halfWidth);

            // 4 mặt bên tam giác hướng pháp tuyến ra ngoài (CCW)
            AddSubdividedTriFace(apex, bFL, bFR, subdivisions); // Mặt trước (+Z)
            AddSubdividedTriFace(apex, bFR, bBR, subdivisions); // Mặt phải (+X)
            AddSubdividedTriFace(apex, bBR, bBL, subdivisions); // Mặt sau (-Z)
            AddSubdividedTriFace(apex, bBL, bFL, subdivisions); // Mặt trái (-X)

            // Mặt đáy vuông hướng pháp tuyến xuống dưới (-Y, CCW khi nhìn từ dưới lên)
            int[,] baseGrid = new int[subdivisions + 1, subdivisions + 1];
            for (int u = 0; u <= subdivisions; u++)
            {
                float fu = u / (float)subdivisions;
                for (int v = 0; v <= subdivisions; v++)
                {
                    float fv = v / (float)subdivisions;
                    Vector3 topEdge = Vector3.Lerp(bFL, bBL, fu);
                    Vector3 botEdge = Vector3.Lerp(bFR, bBR, fu);
                    baseGrid[u, v] = GetOrAddWelded(Vector3.Lerp(topEdge, botEdge, fv));
                }
            }

            for (int u = 0; u < subdivisions; u++)
            {
                for (int v = 0; v < subdivisions; v++)
                {
                    int i00 = baseGrid[u, v];
                    int i10 = baseGrid[u + 1, v];
                    int i11 = baseGrid[u + 1, v + 1];
                    int i01 = baseGrid[u, v + 1];
                    mesh.Triangles.Add(new TeddyTriangle(i00, i10, i11));
                    mesh.Triangles.Add(new TeddyTriangle(i00, i11, i01));
                }
            }

            // Trục xương sống 3D nối tâm trọng lực tới đỉnh chóp, tâm đáy và 4 góc đáy
            Vector3 center = new Vector3(0f, -halfHeight * 0.35f, 0f);
            mesh.SpineVertices.Add(center);
            mesh.SpineVertices.Add(apex);
            mesh.SpineVertices.Add(new Vector3(0f, -halfHeight, 0f));
            mesh.SpineVertices.Add(bFL);
            mesh.SpineVertices.Add(bFR);
            mesh.SpineVertices.Add(bBR);
            mesh.SpineVertices.Add(bBL);
            for (int k = 1; k < mesh.SpineVertices.Count; k++)
                mesh.SpineEdges.Add((0, k));

            mesh.BuildConnectivity();
            mesh.RecalculateNormals();
            return mesh;
        }

        /// <summary>
        /// Tạo Khối Ngôi Sao 5 Cánh 3D Đa Diện Nổi (Faceted 3D Star — 20 mặt vát kim cương, đa tạp kín χ = 2).
        /// </summary>
        public static TeddyMesh CreateStar3D(float outerRadius = 125f, int subdivisions = 4)
        {
            TeddyMesh mesh = new TeddyMesh
            {
                BaseColor = Color.FromArgb(245, 158, 11)
            };

            float innerRadius = outerRadius * 0.42f;
            float zPeak = outerRadius * 0.36f;

            var weldMap = new Dictionary<(int, int, int), int>();
            int GetOrAddWelded(Vector3 p)
            {
                var key = ((int)MathF.Round(p.X * 64f), (int)MathF.Round(p.Y * 64f), (int)MathF.Round(p.Z * 64f));
                if (weldMap.TryGetValue(key, out int idx)) return idx;
                idx = mesh.Vertices.Count;
                mesh.Vertices.Add(p);
                weldMap[key] = idx;
                return idx;
            }

            void AddSubdividedTriFace(Vector3 a, Vector3 b, Vector3 c, int n)
            {
                int[,] grid = new int[n + 1, n + 1];
                for (int i = 0; i <= n; i++)
                {
                    for (int j = 0; j <= i; j++)
                    {
                        float wa = (n - i) / (float)n;
                        float wb = (i - j) / (float)n;
                        float wc = j / (float)n;
                        grid[i, j] = GetOrAddWelded(a * wa + b * wb + c * wc);
                    }
                }

                for (int i = 0; i < n; i++)
                {
                    for (int j = 0; j <= i; j++)
                    {
                        mesh.Triangles.Add(new TeddyTriangle(grid[i, j], grid[i + 1, j], grid[i + 1, j + 1]));
                        if (j < i)
                        {
                            mesh.Triangles.Add(new TeddyTriangle(grid[i, j], grid[i + 1, j + 1], grid[i, j + 1]));
                        }
                    }
                }
            }

            Vector3[] ring = new Vector3[10];
            for (int k = 0; k < 10; k++)
            {
                // Đỉnh 0 hướng thẳng lên trên (+Y), duyệt ngược chiều kim đồng hồ (CCW) trong mặt phẳng XY
                float ang = MathF.PI * 0.5f + k * (MathF.PI / 5f);
                float r = (k % 2 == 0) ? outerRadius : innerRadius;
                ring[k] = new Vector3(r * MathF.Cos(ang), r * MathF.Sin(ang), 0f);
            }

            Vector3 frontPeak = new Vector3(0f, 0f, zPeak);
            Vector3 backPeak = new Vector3(0f, 0f, -zPeak);

            for (int k = 0; k < 10; k++)
            {
                int next = (k + 1) % 10;
                AddSubdividedTriFace(frontPeak, ring[k], ring[next], subdivisions); // Mặt vát phía trước (+Z)
                AddSubdividedTriFace(backPeak, ring[next], ring[k], subdivisions);  // Mặt vát phía sau (-Z)
            }

            // Trục xương sống 3D hình sao: Tâm O nối tới 5 đỉnh cánh sao và 2 đỉnh nổi trước/sau
            mesh.SpineVertices.Add(Vector3.Zero);
            for (int k = 0; k < 10; k += 2)
                mesh.SpineVertices.Add(ring[k]);
            mesh.SpineVertices.Add(frontPeak);
            mesh.SpineVertices.Add(backPeak);
            for (int k = 1; k < mesh.SpineVertices.Count; k++)
                mesh.SpineEdges.Add((0, k));

            mesh.BuildConnectivity();
            mesh.RecalculateNormals();
            return mesh;
        }

        /// <summary>
        /// Tạo Khối Hình Thang / Chóp Cụt Cân 3D (Trapezoidal Frustum — 12 cạnh khung chính sắc nét, đa tạp kín χ = 2).
        /// </summary>
        public static TeddyMesh CreateTrapezoid3D(
            float bottomHalfW = 122f,
            float topHalfW = 68f,
            float halfHeight = 92f,
            float bottomHalfD = 96f,
            int subdivisions = 6)
        {
            TeddyMesh mesh = new TeddyMesh
            {
                BaseColor = Color.FromArgb(139, 92, 246)
            };

            float topHalfD = bottomHalfD * 0.68f;
            var vertMap = new Dictionary<(int, int, int), int>();

            int GetOrAddVertex(int gx, int gy, int gz)
            {
                var key = (gx, gy, gz);
                if (vertMap.TryGetValue(key, out int idx))
                    return idx;

                float ty = gy / (float)subdivisions;
                float halfW = bottomHalfW + (topHalfW - bottomHalfW) * ty;
                float halfD = bottomHalfD + (topHalfD - bottomHalfD) * ty;

                float fx = -halfW + (2f * halfW * gx / subdivisions);
                float fy = -halfHeight + (2f * halfHeight * ty);
                float fz = -halfD + (2f * halfD * gz / subdivisions);

                idx = mesh.Vertices.Count;
                mesh.Vertices.Add(new Vector3(fx, fy, fz));
                vertMap[key] = idx;
                return idx;
            }

            void AddFaceGrid(Func<int, int, (int, int, int)> coordFunc, bool flipWinding)
            {
                for (int u = 0; u < subdivisions; u++)
                {
                    for (int v = 0; v < subdivisions; v++)
                    {
                        var c00 = coordFunc(u, v);
                        var c10 = coordFunc(u + 1, v);
                        var c11 = coordFunc(u + 1, v + 1);
                        var c01 = coordFunc(u, v + 1);

                        int i00 = GetOrAddVertex(c00.Item1, c00.Item2, c00.Item3);
                        int i10 = GetOrAddVertex(c10.Item1, c10.Item2, c10.Item3);
                        int i11 = GetOrAddVertex(c11.Item1, c11.Item2, c11.Item3);
                        int i01 = GetOrAddVertex(c01.Item1, c01.Item2, c01.Item3);

                        if (!flipWinding)
                        {
                            mesh.Triangles.Add(new TeddyTriangle(i00, i10, i11));
                            mesh.Triangles.Add(new TeddyTriangle(i00, i11, i01));
                        }
                        else
                        {
                            mesh.Triangles.Add(new TeddyTriangle(i00, i11, i10));
                            mesh.Triangles.Add(new TeddyTriangle(i00, i01, i11));
                        }
                    }
                }
            }

            int N = subdivisions;
            AddFaceGrid((u, v) => (u, v, N), false); // Mặt trước (+Z)
            AddFaceGrid((u, v) => (u, v, 0), true);  // Mặt sau (-Z)
            AddFaceGrid((u, v) => (N, u, v), false); // Mặt phải (+X)
            AddFaceGrid((u, v) => (0, u, v), true);  // Mặt trái (-X)
            AddFaceGrid((u, v) => (u, N, v), true);  // Mặt trên (+Y)
            AddFaceGrid((u, v) => (u, 0, v), false); // Mặt dưới (-Y)

            float midHalfW = 0.5f * (bottomHalfW + topHalfW);
            float midHalfD = 0.5f * (bottomHalfD + topHalfD);
            mesh.SpineVertices.Add(Vector3.Zero);
            mesh.SpineVertices.Add(new Vector3(midHalfW, 0f, 0f));
            mesh.SpineVertices.Add(new Vector3(-midHalfW, 0f, 0f));
            mesh.SpineVertices.Add(new Vector3(0f, halfHeight, 0f));
            mesh.SpineVertices.Add(new Vector3(0f, -halfHeight, 0f));
            mesh.SpineVertices.Add(new Vector3(0f, 0f, midHalfD));
            mesh.SpineVertices.Add(new Vector3(0f, 0f, -midHalfD));
            for (int k = 1; k <= 6; k++)
                mesh.SpineEdges.Add((0, k));

            mesh.BuildConnectivity();
            mesh.RecalculateNormals();
            return mesh;
        }
    }
}
