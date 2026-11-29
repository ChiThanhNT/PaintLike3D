using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Linq;
using System.Numerics;
using System.Windows.Forms;

namespace PaintLike.Teddy
{

    /// [TV3-06A & TV3-06B] Cửa sổ Không Gian Dựng Hình 3D Độc Lập (Teddy 3D Studio - ACM SIGGRAPH '99)
    /// Áp dụng kiến trúc 2 giai đoạn tường minh:
    /// - GIAI ĐOẠN 1 (Chỉ Vẽ 2D): Kéo Chuột Trái để phác thảo nét 2D vào lớp TeddySketch2DLayer (Chuột Phải xoay 3D, Con lăn Zoom).
    /// - GIAI ĐOẠN 2 (Click Nút Chạy 3D): Chỉ khi người dùng bấm vào các nút thuật toán 3D
    ///   (Tạo Khối 3D, Dán Nét / Tô Vùng, Đặt Vòng Đế, Đùn / Khoét 3D, Cắt Khối 3D, Mượt Bezier 3D, Uốn 3D)
    ///   thì thuật toán tương ứng mới được thực thi trên khối 3D.

    public class TeddyStudioDialog : Form
    {
        private class StudioHistoryState
        {
            public List<TeddyMesh> Meshes { get; set; } = new List<TeddyMesh>();
            public List<SketchStroke2D> SketchStrokes { get; set; } = new List<SketchStroke2D>();
            public bool HasManualAxisOverride { get; set; } = false;
            public Vector3 ManualAxisOriginWorld { get; set; } = Vector3.Zero;
            public Quaternion ManualAxisRotation { get; set; } = Quaternion.Identity;
        }

        private readonly List<TeddyMesh> _sceneMeshes = new List<TeddyMesh>();
        private TeddyMesh? _selectedMesh = null;
        private TeddySurfaceLine? _selectedSurfaceLine = null;
        private readonly TeddyMesh _emptyMesh = new TeddyMesh();

        private TeddyMesh CurrentMesh => _selectedMesh ?? (_sceneMeshes.Count > 0 ? _sceneMeshes[_sceneMeshes.Count - 1] : _emptyMesh);
        private TeddyMesh ActiveMesh => CurrentMesh;

        private readonly VirtualTrackballCamera _camera = new VirtualTrackballCamera();
        private TeddyRenderStyle _renderStyle = TeddyRenderStyle.PenAndInk;
        private TeddyAlgorithmStepView _algorithmStepView = TeddyAlgorithmStepView.Final3DModel;

        // Lớp Phác Thảo 2D độc lập (Stage A)
        private readonly TeddySketch2DLayer _sketchLayer = new TeddySketch2DLayer();
        private Sketch2DToolMode _sketchToolMode = Sketch2DToolMode.DrawStroke;

        // Undo / Redo Kép (3D Mesh + 2D Sketch Buffer)
        private readonly Stack<StudioHistoryState> _undoStack = new Stack<StudioHistoryState>();
        private readonly Stack<StudioHistoryState> _redoStack = new Stack<StudioHistoryState>();

        // Trạng thái vẽ nét tạm thời trên Viewport
        private readonly List<PointF> _activeStroke = new List<PointF>();
        private bool _isDrawingStroke = false;
        private Point _currentMousePos = Point.Empty;
        private bool _isMouseInViewport = false;
        private Color _surfacePaintColor = Color.FromArgb(37, 99, 235);
        private Color _modelBaseColor = Color.FromArgb(244, 162, 97);

        // Click chọn đối tượng 2D / 3D
        private Point _mouseDownPos = Point.Empty;
        private bool _hasMovedSignificantly = false;

        // Trạng thái Hệ Trục Tọa Độ 3D (Oxyz) & La bàn Trục 3D & Di chuyển Khối 3D
        private bool _show3DAxes = true;
        private TeddyAxisSnapView _hoveredGizmoAxis = TeddyAxisSnapView.None;
        private TeddyAxisDragHandle _hoveredWorldAxisHandle = TeddyAxisDragHandle.None;
        private bool _isDraggingMesh3D = false;
        private bool _dragMoved = false;
        private TeddyAxisDragHandle _activeAxisDragHandle = TeddyAxisDragHandle.None;
        private Vector3 _dragAxisWorldDir = Vector3.Zero;
        private readonly List<TeddyMesh> _draggingTargetMeshes = new List<TeddyMesh>();
        private Point _lastDragMousePos = Point.Empty;
        private bool _isDraggingStroke2D = false;
        private SketchStroke2D? _draggingTargetStroke2D = null;

        // Xoay độc lập từng hình 3D quanh tâm O riêng (không xoay các hình khác)
        private bool _isRotatingObject3D = false;
        private bool _rotateMoved = false;
        private Point _lastRotateMousePos = Point.Empty;
        private readonly List<TeddyMesh> _rotatingTargetMeshes = new List<TeddyMesh>();
        private Vector3 _rotatingPivotWorld = Vector3.Zero;

        // Trạng thái Nhập Thủ Công Trục Tọa Độ O(X, Y, Z) & Góc Xoay (Rx, Ry, Rz)
        private bool _hasManualAxisOverride = false;
        private Vector3 _manualAxisOriginWorld = Vector3.Zero;
        private Quaternion _manualAxisRotation = Quaternion.Identity;
        private bool _manualCoordOnlyAxes = false;
        private bool _suppressManualCoordEvents = false;
        private bool _manualCoordUserMovedPanel = false;
        private bool _isDraggingManualCoordPanel = false;
        private Point _manualCoordDragOffset = Point.Empty;
        private DateTime _lastSpinUndoTime = DateTime.MinValue;

        // Trạng thái & Mẫu đường cắt 3D (Thẳng, Zíc-zắc, Cong, Lượn sóng, Bậc thang, Chữ V, Cắt tự do)
        private TeddyCutPattern _activeCutPattern = TeddyCutPattern.Freehand;
        private TeddyCutActionMode _cutActionMode = TeddyCutActionMode.SplitIntoTwoMeshes;
        private TeddyCutPieceVisibility _cutPieceVisibility = TeddyCutPieceVisibility.Visible;
        private TeddyCutSurfaceViewMode _cutSurfaceViewMode = TeddyCutSurfaceViewMode.HighlightedCrossSection;
        private Color? _cutFillColor = null;
        private bool _flipCutRemoveSide = false;
        private float _cutAmplitudePx = 22f;
        private int _cutPeriodCount = 5;

        // [TV3-09] Thống kê Benchmark Hình học 3D & Thời gian thực thi thuật toán
        private bool _showBenchmarkOverlay = false;
        private double _lastAlgoExecutionMs = 0.0;
        private string _lastAlgoName = "Sẵn sàng";

        // UI Controls
        private Panel _panelTopRibbon = null!;
        private Panel _floatingRightClickToolbar = null!;
        private Panel _contextToolbarHeader = null!;
        private Button _btnPinContextToolbar = null!;
        private Button _btnCloseContextToolbar = null!;
        private bool _isContextToolbarPinned = false;
        private bool _isDraggingContextToolbar = false;
        private Point _contextToolbarDragOffset = Point.Empty;
        private Panel _viewportPanel = null!;
        private Panel _panelStatusBar = null!;
        private Label _lblModeBadge = null!;
        private Label _lblStatusText = null!;
        private Label _lblMeshStats = null!;
        private ToolTip _toolTip = null!;
        private readonly Dictionary<TeddyAlgorithmStepView, Button> _stepViewButtons = new Dictionary<TeddyAlgorithmStepView, Button>();
        private readonly Dictionary<TeddyCutPattern, Button> _cutPatternButtons = new Dictionary<TeddyCutPattern, Button>();

        // Nút Khởi tạo, Hình cơ bản & Quản lý Nháp 2D / Lịch sử
        private Button _btnInitBlank = null!;
        private Button _btnSphere = null!;
        private Button _btnCube = null!;
        private Button _btnTriangle = null!;
        private Button _btnStar = null!;
        private Button _btnTrapezoid = null!;
        private Button _btnToolDraw2D = null!;
        private Button _btnToolErase2D = null!;
        private Button _btnClose2DStroke = null!;
        private Button _btnClearSketch2D = null!;
        private Button _btnUndo = null!;
        private Button _btnRedo = null!;
        private Button _btnDeleteSelected = null!;

        // Nút Camera & Render & Màu
        private Button _btnStylePenInk = null!;
        private Button _btnStyleSmooth = null!;
        private Button _btnStyleWire = null!;
        private Button _btnModelColor = null!;
        private Button _btnPaintColor = null!;
        private Button _btnResetCam = null!;
        private Button _btnToggle3DAxes = null!;

        // Nút Cắt & Xuất .OBJ / .PNG
        private Button _btnCutFillColor = null!;
        private Button _btnCutPieceVis = null!;
        private Button _btnFlipCutSide = null!;
        private Button _btnImportObj = null!;
        private Button _btnExportObj = null!;
        private Button _btnExportPng = null!;

        // Các nút Click-to-Apply Thuật Toán 3D & Chuyển đổi 2 chiều 2D <-> 3D (Stage B)
        private Button _btnApplyInflate3D = null!;
        private Button _btnConvert3DTo2D = null!;
        private Button _btnApplyPaint3D = null!;
        private Button _btnApplyFillColor3D = null!;
        private Button _btnApplyBaseRing3D = null!;
        private Button _btnApplyExtrude3D = null!;
        private Button _btnApplyCut3D = null!;
        private Button _btnApplyBezierSmooth3D = null!;
        private Button _btnApplyBend3D = null!;
        private Button _btnPopupMove3D = null!;
        private Button _btnManualCoords = null!;

        // Bảng Nhập Thủ Công Tọa Độ Trục Oxyz & Góc Xoay
        private Panel _manualCoordPanel = null!;
        private Button _btnTargetShapeAndAxis = null!;
        private Button _btnTargetAxisOnly = null!;
        private NumericUpDown _numPosX = null!;
        private NumericUpDown _numPosY = null!;
        private NumericUpDown _numPosZ = null!;
        private NumericUpDown _numRotX = null!;
        private NumericUpDown _numRotY = null!;
        private NumericUpDown _numRotZ = null!;

        public TeddyStudioDialog()
        {
            this.Text = "Teddy 3D Freeform Modeler — Dựng Hình 3D Độc Lập Từ Phác Thảo 2D (SIGGRAPH '99)";
            this.ClientSize = new Size(1280, 800);
            this.MinimumSize = new Size(1160, 680);
            this.StartPosition = FormStartPosition.CenterScreen;
            this.WindowState = FormWindowState.Maximized;
            this.BackColor = UITheme.BgWorkspace;
            this.ForeColor = UITheme.TextPrimary;
            this.Font = UITheme.FontBody;
            this.DoubleBuffered = true;
            this.KeyPreview = true;

            InitializeStudioLayout();
            this.Shown += (s, e) =>
            {
                if (!_manualCoordUserMovedPanel) PositionManualCoordPanelDefault();
                SyncManualCoordInputsFromScene(force: true);
            };
            UpdateStyleButtonSelection();
            UITheme.SetButtonSelected(_btnToggle3DAxes, _show3DAxes);
            UITheme.SetButtonSelected(_btnManualCoords, _manualCoordPanel.Visible);
            UpdateManualCoordTargetButtons();
            Update2DToolSelection();
            UpdateCutPatternToolbarState();
            UpdateDeleteButtonState();
            UpdateStatus("Chế độ Phác thảo 2D: Kéo Chuột Trái vẽ nét 2D (Chuột Phải xoay 3D), hoặc nhập trực tiếp tọa độ O(X, Y, Z) & Góc xoay ở khung góc phải!");
        }

        private void InitializeStudioLayout()
        {
            _toolTip = new ToolTip
            {
                InitialDelay = 180,
                ReshowDelay = 80,
                AutoPopDelay = 9000,
                ShowAlways = true
            };

            // =========================================================================
            // 1A. THANH RIBBON TRÊN CÙNG: KHỞI TẠO, PHÁC THẢO 2D, CAMERA, CẮT & XUẤT
            // =========================================================================
            _panelTopRibbon = new Panel
            {
                Dock = DockStyle.Top,
                Height = 96,
                BackColor = UITheme.BgToolbar
            };
            typeof(Panel).InvokeMember("DoubleBuffered",
                System.Reflection.BindingFlags.SetProperty | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic,
                null, _panelTopRibbon, new object[] { true });
            _panelTopRibbon.Paint += PanelTopRibbon_Paint;

            // --- Nhóm 1: KHỞI TẠO, HÌNH MẪU & PHÁC THẢO 2D (X: 8..486) ---
            _btnInitBlank = CreateRibbonButton(_panelTopRibbon, new Rectangle(13, 11, 60, 29), IconType.Plus, "Init Mới", ButtonVariant.Primary,
                "Xóa sạch không gian để bắt đầu phác thảo 2D mới");
            _btnInitBlank.Click += (s, e) => ResetToBlankScene();

            _btnSphere = CreateRibbonButton(_panelTopRibbon, new Rectangle(76, 11, 68, 29), IconType.Circle, "Khối Cầu", ButtonVariant.Default,
                "Triển khai hình vẽ 2D Hình Tròn (Khối Cầu) lên lớp phác thảo. Bấm [Tạo Khối 3D] để dựng thành Khối Cầu 3D!");
            _btnSphere.Click += (s, e) => DeployPresetAs2DSketch("Sphere", Color.FromArgb(244, 162, 97), "Khối Cầu");

            _btnCube = CreateRibbonButton(_panelTopRibbon, new Rectangle(147, 11, 68, 29), IconType.Rectangle, "Khối Hộp", ButtonVariant.Default,
                "Triển khai hình vẽ 2D Hình Vuông (Khối Hộp) lên lớp phác thảo. Bấm [Tạo Khối 3D] để dựng thành Khối Hộp 3D!");
            _btnCube.Click += (s, e) => DeployPresetAs2DSketch("Cube", Color.FromArgb(99, 179, 237), "Khối Hộp");

            _btnTriangle = CreateRibbonButton(_panelTopRibbon, new Rectangle(218, 11, 74, 29), IconType.Triangle, "Tam Giác", ButtonVariant.Default,
                "Triển khai hình vẽ 2D Tam Giác lên lớp phác thảo. Bấm [Tạo Khối 3D] để dựng thành Khối Chóp 3D!");
            _btnTriangle.Click += (s, e) => DeployPresetAs2DSketch("Triangle", Color.FromArgb(16, 185, 129), "Tam Giác");

            _btnStar = CreateRibbonButton(_panelTopRibbon, new Rectangle(295, 11, 74, 29), IconType.Star, "Ngôi Sao", ButtonVariant.Default,
                "Triển khai hình vẽ 2D Ngôi Sao 5 cánh lên lớp phác thảo. Bấm [Tạo Khối 3D] để dựng thành Khối Ngôi Sao 3D vát mặt!");
            _btnStar.Click += (s, e) => DeployPresetAs2DSketch("Star", Color.FromArgb(245, 158, 11), "Ngôi Sao");

            _btnTrapezoid = CreateRibbonButton(_panelTopRibbon, new Rectangle(372, 11, 82, 29), IconType.Trapezoid, "Hình Thang", ButtonVariant.Default,
                "Triển khai hình vẽ 2D Hình Thang Cân lên lớp phác thảo. Bấm [Tạo Khối 3D] để dựng thành Khối Hình Thang / Chóp Cụt 3D!");
            _btnTrapezoid.Click += (s, e) => DeployPresetAs2DSketch("Trapezoid", Color.FromArgb(139, 92, 246), "Hình Thang");

            _btnToolDraw2D = CreateRibbonButton(_panelTopRibbon, new Rectangle(13, 44, 62, 28), IconType.Rename, "Vẽ 2D", ButtonVariant.Default,
                "Chế độ vẽ phác thảo 2D bằng Chuột Trái (Nhấn phím F1 để chuyển đổi nhanh giữa Vẽ và Di chuyển vật thể)");
            _btnToolDraw2D.Click += (s, e) =>
            {
                _sketchToolMode = Sketch2DToolMode.DrawStroke;
                Update2DToolSelection();
                UpdateStatus("Đang bật [Vẽ 2D]: Kéo Chuột Trái vẽ nét nháp 2D, Chuột Phải xoay 3D, Con lăn Zoom.");
            };

            _btnToolErase2D = CreateRibbonButton(_panelTopRibbon, new Rectangle(78, 44, 62, 28), IconType.Eraser, "Tẩy 2D", ButtonVariant.Default,
                "Chế độ tẩy xóa nét nháp 2D trên lớp phác thảo");
            _btnToolErase2D.Click += (s, e) =>
            {
                _sketchToolMode = Sketch2DToolMode.EraseStroke;
                Update2DToolSelection();
                UpdateStatus("Đang bật [Tẩy 2D]: Kéo Chuột Trái qua các nét nháp 2D để xóa nét vẽ phác thảo.");
            };

            _btnUndo = CreateRibbonButton(_panelTopRibbon, new Rectangle(143, 44, 66, 28), IconType.Undo, "Hoàn tác", ButtonVariant.Default,
                "Hoàn tác bước vẽ 2D hoặc dựng hình 3D trước đó (Ctrl+Z)");
            _btnUndo.Click += (s, e) => PerformUndo();

            _btnRedo = CreateRibbonButton(_panelTopRibbon, new Rectangle(212, 44, 66, 28), IconType.Redo, "Làm lại", ButtonVariant.Default,
                "Làm lại bước vừa hoàn tác (Ctrl+Y)");
            _btnRedo.Click += (s, e) => PerformRedo();

            _btnClose2DStroke = CreateRibbonButton(_panelTopRibbon, new Rectangle(281, 44, 68, 28), IconType.Circle, "Khép kín", ButtonVariant.Default,
                "Nối khép kín điểm đầu và điểm cuối của nét phác thảo 2D đang chọn (hoặc nét cuối cùng)");
            _btnClose2DStroke.Click += (s, e) =>
            {
                if (!_sketchLayer.HasStrokes)
                {
                    UpdateStatus("Chưa có nét 2D nào để khép kín.");
                    return;
                }
                PushUndoState();
                if (_sketchLayer.CloseSelectedOrLastStroke())
                {
                    UpdateStatus("Đã nối khép kín nét 2D! Bấm [Tạo Khối 3D] hoặc [Đặt Vòng Đế] để áp dụng 3D.");
                    _viewportPanel.Invalidate();
                }
            };

            _btnClearSketch2D = CreateRibbonButton(_panelTopRibbon, new Rectangle(352, 44, 68, 28), IconType.Eraser, "Xóa nháp", ButtonVariant.Default,
                "Xóa toàn bộ các nét phác thảo 2D tạm thời trong bộ đệm");
            _btnClearSketch2D.Click += (s, e) =>
            {
                if (!_sketchLayer.HasStrokes) return;
                PushUndoState();
                _sketchLayer.Clear();
                UpdateDeleteButtonState();
                UpdateStatus("Đã xóa toàn bộ nét phác thảo 2D.");
                _viewportPanel.Invalidate();
            };

            _btnDeleteSelected = CreateRibbonButton(_panelTopRibbon, new Rectangle(423, 44, 58, 28), IconType.Trash, "Xóa", ButtonVariant.Default,
                "Xóa nét 2D, nét bề mặt 3D hoặc khối 3D đang được chọn (Phím Delete)");
            _btnDeleteSelected.Enabled = false;
            _btnDeleteSelected.Click += (s, e) => DeleteSelectedEntity();

            // --- Nhóm 2: CAMERA TRACKBALL & RENDER (X: 492..778) ---
            _btnStylePenInk = CreateRibbonButton(_panelTopRibbon, new Rectangle(497, 11, 88, 29), IconType.Rename, "Pen & Ink", ButtonVariant.Default,
                "Phong cách phác họa nét mực + viền đen Silhouette thời gian thực (Hình 1 bài báo)");
            _btnStylePenInk.Click += (s, e) => SetRenderStyle(TeddyRenderStyle.PenAndInk);

            _btnStyleSmooth = CreateRibbonButton(_panelTopRibbon, new Rectangle(588, 11, 92, 29), IconType.Opacity, "Tô bóng 3D", ButtonVariant.Default,
                "Chế độ tô bóng khối 3D Studio mượt (Blinn-Phong + Rim Light)");
            _btnStyleSmooth.Click += (s, e) => SetRenderStyle(TeddyRenderStyle.SmoothShaded);

            _btnStyleWire = CreateRibbonButton(_panelTopRibbon, new Rectangle(683, 11, 91, 29), IconType.Hexagon, "Lưới + Spine", ButtonVariant.Default,
                "Hiển thị Lưới tam giác + Nét trục chính + Trục Xương Sống (Spine) trong suốt, tự động đổi màu các cạnh & trục bị che khuất!");
            _btnStyleWire.Click += (s, e) => SetRenderStyle(TeddyRenderStyle.WireframeSpine);

            _btnResetCam = CreateRibbonButton(_panelTopRibbon, new Rectangle(497, 44, 68, 28), IconType.ZoomIn, "Góc gốc", ButtonVariant.Default,
                "Đưa hình đang chọn (và góc nhìn Camera) về hướng mặc định ban đầu (Space)");
            _btnResetCam.Click += (s, e) => ResetActiveRotationAndCamera();

            _btnToggle3DAxes = CreateRibbonButton(_panelTopRibbon, new Rectangle(568, 44, 66, 28), IconType.Axes3D, "Trục 3D", ButtonVariant.Default,
                "Bật / Tắt Hệ trục tọa độ 3D Oxyz (X Đỏ, Y Xanh lá, Z Xanh dương) & La bàn Trục 3D (Phím A)");
            _btnToggle3DAxes.Click += (s, e) => Toggle3DAxes();

            _btnModelColor = new Button { Bounds = new Rectangle(637, 44, 72, 28) };
            UITheme.StyleButton(_btnModelColor, IconType.ColorPalette, "Màu khối", ButtonVariant.Default, false,
                _toolTip, "Đổi màu sắc chất liệu của khối 3D", () => _modelBaseColor);
            _btnModelColor.Click += (s, e) =>
            {
                using var cd = new ColorDialog { Color = _modelBaseColor, FullOpen = true };
                if (cd.ShowDialog(this) == DialogResult.OK)
                {
                    _modelBaseColor = cd.Color;
                    if (_selectedMesh != null) _selectedMesh.BaseColor = _modelBaseColor;
                    else foreach (var m in _sceneMeshes) m.BaseColor = _modelBaseColor;
                    _btnModelColor.Invalidate();
                    _viewportPanel.Invalidate();
                }
            };
            _panelTopRibbon.Controls.Add(_btnModelColor);

            _btnPaintColor = new Button { Bounds = new Rectangle(712, 44, 62, 28) };
            UITheme.StyleButton(_btnPaintColor, IconType.ColorPalette, "Màu bút", ButtonVariant.Default, false,
                _toolTip, "Đổi màu bút vẽ 2D / trang trí bề mặt 3D", () => _surfacePaintColor);
            _btnPaintColor.Click += (s, e) =>
            {
                using var cd = new ColorDialog { Color = _surfacePaintColor, FullOpen = true };
                if (cd.ShowDialog(this) == DialogResult.OK)
                {
                    _surfacePaintColor = cd.Color;
                    _btnPaintColor.Invalidate();
                    _viewportPanel.Invalidate();
                }
            };
            _panelTopRibbon.Controls.Add(_btnPaintColor);

            // --- Nhóm 3: MẪU ĐƯỜNG CẮT 3D (X: 783..1131) ---
            AddCutPatternButton(new Rectangle(788, 11, 56, 29), IconType.CutFreehand, "Tự Do", TeddyCutPattern.Freehand,
                "Mẫu vẽ nét 2D tự do (dùng để tạo khối 3D, vẽ mặt hoặc cắt tự do)");
            AddCutPatternButton(new Rectangle(847, 11, 54, 29), IconType.CutStraight, "Thẳng", TeddyCutPattern.Straight,
                "Mẫu đường cắt Thẳng: Kéo Chuột Trái tạo đường cắt 2D thẳng, sau đó bấm [Cắt Khối 3D]");
            AddCutPatternButton(new Rectangle(904, 11, 60, 29), IconType.CutZigzag, "Zíc-zắc", TeddyCutPattern.Zigzag,
                "Mẫu đường cắt Zíc-zắc: Kéo Chuột Trái tạo đường răng cưa 2D, sau đó bấm [Cắt Khối 3D]");
            AddCutPatternButton(new Rectangle(967, 11, 52, 29), IconType.CutCurved, "Cong", TeddyCutPattern.Curved,
                "Mẫu đường cắt Cong: Kéo Chuột Trái tạo đường cong vòm 2D, sau đó bấm [Cắt Khối 3D]");
            AddCutPatternButton(new Rectangle(1022, 11, 52, 29), IconType.CutWave, "Sóng", TeddyCutPattern.Wave,
                "Mẫu đường cắt Lượn Sóng: Kéo Chuột Trái tạo đường sóng Sin 2D, sau đó bấm [Cắt Khối 3D]");
            AddCutPatternButton(new Rectangle(1077, 11, 50, 29), IconType.CutStepped, "Bậc", TeddyCutPattern.Stepped,
                "Mẫu đường cắt Bậc Thang: Kéo Chuột Trái tạo đường bậc thang 2D, sau đó bấm [Cắt Khối 3D]");

            AddCutPatternButton(new Rectangle(788, 44, 56, 28), IconType.CutChevronV, "Chữ V", TeddyCutPattern.ChevronV,
                "Mẫu đường cắt Chữ V: Kéo Chuột Trái tạo đường gấp khúc chữ V 2D, sau đó bấm [Cắt Khối 3D]");

            _btnCutFillColor = new Button { Bounds = new Rectangle(847, 44, 80, 28) };
            UITheme.StyleButton(_btnCutFillColor, IconType.ColorPalette, "Màu trong", ButtonVariant.Default, false,
                _toolTip, "Màu phía trong hình khối tại vết cắt (mặc định sẫm màu hơn bên ngoài)",
                () => _cutFillColor ?? Color.FromArgb(
                    (int)(_modelBaseColor.R * 0.56f),
                    (int)(_modelBaseColor.G * 0.52f),
                    (int)(_modelBaseColor.B * 0.54f)));
            _btnCutFillColor.Click += (s, e) =>
            {
                Color initColor = _cutFillColor ?? Color.FromArgb(
                    (int)(_modelBaseColor.R * 0.56f),
                    (int)(_modelBaseColor.G * 0.52f),
                    (int)(_modelBaseColor.B * 0.54f));
                using var cd = new ColorDialog { Color = initColor, FullOpen = true };
                if (cd.ShowDialog(this) == DialogResult.OK)
                {
                    _cutFillColor = cd.Color;
                    _btnCutFillColor.Invalidate();
                    _viewportPanel.Invalidate();
                }
            };
            _panelTopRibbon.Controls.Add(_btnCutFillColor);

            _btnCutPieceVis = new Button { Bounds = new Rectangle(930, 44, 108, 28) };
            _btnCutPieceVis.Click += (s, e) =>
            {
                _cutPieceVisibility = _cutPieceVisibility == TeddyCutPieceVisibility.Visible
                    ? TeddyCutPieceVisibility.Hidden
                    : TeddyCutPieceVisibility.Visible;
                UpdateCutPatternToolbarState();
                UpdateStatus(_cutPieceVisibility == TeddyCutPieceVisibility.Visible
                    ? "Đang GIỮ & HIỆN phần bị cắt cùng mặt trong tô sẫm màu."
                    : "Đang ẨN tạm phần bị cắt để nhìn trực diện vào mặt trong tô sẫm màu.");
                _viewportPanel.Invalidate();
            };
            _panelTopRibbon.Controls.Add(_btnCutPieceVis);

            _btnFlipCutSide = new Button { Bounds = new Rectangle(1041, 44, 68, 28) };
            UITheme.StyleButton(_btnFlipCutSide, IconType.Arrows, "Đảo bên", ButtonVariant.Default, false,
                _toolTip, "Đảo chiều phía bị cắt (Trái <-> Phải)");
            _btnFlipCutSide.Click += (s, e) =>
            {
                _flipCutRemoveSide = !_flipCutRemoveSide;
                UITheme.SetButtonSelected(_btnFlipCutSide, _flipCutRemoveSide);
                UpdateStatus(_flipCutRemoveSide ? "Đã đảo phía bị cắt sang chiều ngược lại." : "Đã trở về chiều cắt mặc định.");
                _viewportPanel.Invalidate();
            };
            _panelTopRibbon.Controls.Add(_btnFlipCutSide);

            // --- Nhóm 4: XUẤT / NHẬP .OBJ & XUẤT ẢNH .PNG ĐỘC LẬP (X: 1136..1274) ---
            _btnImportObj = CreateRibbonButton(_panelTopRibbon, new Rectangle(1141, 11, 64, 29), IconType.Import, "Mở .OBJ", ButtonVariant.Default,
                "Mở file mô hình 3D định dạng Wavefront .OBJ");
            _btnImportObj.Click += BtnImportObj_Click;

            _btnExportObj = CreateRibbonButton(_panelTopRibbon, new Rectangle(1208, 11, 64, 29), IconType.Save, "Lưu .OBJ", ButtonVariant.Accent,
                "Xuất mô hình 3D ra file .OBJ tiêu chuẩn (Mục 6 bài báo)");
            _btnExportObj.Click += BtnExportObj_Click;

            _btnExportPng = CreateRibbonButton(_panelTopRibbon, new Rectangle(1141, 44, 131, 28), IconType.Export, "Xuất Ảnh PNG", ButtonVariant.Success,
                "Kết xuất mô hình 3D hiện tại ra file ảnh .PNG nền trong suốt (RGBA)");
            _btnExportPng.Click += BtnExportPng_Click;

            // =========================================================================
            // 1B. THANH CÔNG CỤ NỔI KHI CLICK CHUỘT PHẢI (MẪU + THUẬT TOÁN + DI CHUYỂN)
            // =========================================================================
            _floatingRightClickToolbar = new Panel
            {
                Size = new Size(486, 314),
                BackColor = UITheme.BgRibbonGroup,
                Visible = false
            };
            typeof(Panel).InvokeMember("DoubleBuffered",
                System.Reflection.BindingFlags.SetProperty | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic,
                null, _floatingRightClickToolbar, new object[] { true });
            _floatingRightClickToolbar.Paint += FloatingRightClickToolbar_Paint;

            _contextToolbarHeader = new Panel
            {
                Bounds = new Rectangle(1, 1, 484, 30),
                BackColor = UITheme.BgPanelHeader,
                Cursor = Cursors.SizeAll
            };
            _contextToolbarHeader.Paint += (s, e) =>
            {
                using Pen bottomLine = new Pen(UITheme.BorderDefault, 1f);
                e.Graphics.DrawLine(bottomLine, 0, _contextToolbarHeader.Height - 1, _contextToolbarHeader.Width, _contextToolbarHeader.Height - 1);
            };

            Label lblPopupTitle = new Label
            {
                AutoSize = true,
                Location = new Point(10, 7),
                Font = UITheme.FontSmallBold,
                ForeColor = UITheme.TextPrimary,
                BackColor = Color.Transparent,
                Cursor = Cursors.SizeAll,
                Text = "⚡ MẪU HÌNH, THUẬT TOÁN & DI CHUYỂN 3D"
            };
            _contextToolbarHeader.Controls.Add(lblPopupTitle);

            void AttachHeaderDrag(Control ctrl)
            {
                ctrl.MouseDown += (s, e) =>
                {
                    if (e.Button == MouseButtons.Left)
                    {
                        _isDraggingContextToolbar = true;
                        Point screenPt = ctrl.PointToScreen(e.Location);
                        _contextToolbarDragOffset = new Point(
                            screenPt.X - _floatingRightClickToolbar.Left,
                            screenPt.Y - _floatingRightClickToolbar.Top);
                    }
                };
                ctrl.MouseMove += (s, e) =>
                {
                    if (_isDraggingContextToolbar && e.Button == MouseButtons.Left)
                    {
                        Point screenPt = ctrl.PointToScreen(e.Location);
                        int nx = Math.Clamp(screenPt.X - _contextToolbarDragOffset.X, 6, Math.Max(6, _viewportPanel.ClientSize.Width - _floatingRightClickToolbar.Width - 6));
                        int ny = Math.Clamp(screenPt.Y - _contextToolbarDragOffset.Y, 6, Math.Max(6, _viewportPanel.ClientSize.Height - _floatingRightClickToolbar.Height - 6));
                        _floatingRightClickToolbar.Location = new Point(nx, ny);
                    }
                };
                ctrl.MouseUp += (s, e) => { _isDraggingContextToolbar = false; };
            }
            AttachHeaderDrag(_contextToolbarHeader);
            AttachHeaderDrag(lblPopupTitle);

            _btnPinContextToolbar = CreateRibbonButton(_contextToolbarHeader, new Rectangle(388, 3, 62, 24), IconType.Star, "Ghim", ButtonVariant.Default,
                "Ghim giữ thanh công cụ luôn mở trên màn hình (không tự đóng sau khi chọn thuật toán)");
            _btnPinContextToolbar.Click += (s, e) =>
            {
                _isContextToolbarPinned = !_isContextToolbarPinned;
                UITheme.SetButtonSelected(_btnPinContextToolbar, _isContextToolbarPinned);
                UpdateStatus(_isContextToolbarPinned
                    ? "Đã GHIM Thanh Công Cụ Chuột Phải trên màn hình (kéo thanh tiêu đề để dời chỗ, bấm lại [Ghim] hoặc [✕] để tắt)."
                    : "Đã bỏ ghim: Thanh công cụ sẽ tự đóng gọn sau khi thực thi thuật toán.");
            };

            _btnCloseContextToolbar = CreateRibbonButton(_contextToolbarHeader, new Rectangle(454, 3, 26, 24), IconType.None, "✕", ButtonVariant.Default,
                "Đóng thanh công cụ nổi (Esc)");
            _btnCloseContextToolbar.Click += (s, e) => HideFloatingRightClickToolbar();

            _floatingRightClickToolbar.Controls.Add(_contextToolbarHeader);

            // --- Khu vực 1: MẪU BÀI BÁO & HÌNH CƠ BẢN (2D) ---
            CreatePresetButton(new Rectangle(12, 50, 92, 26), "Gấu Teddy", "TeddySilhouette", Color.FromArgb(244, 162, 97),
                "Triển khai hình vẽ 2D Gấu Teddy (Hình 1 & 2 bài báo), sau đó bấm [Tạo Khối 3D] ngay bên dưới!");
            CreatePresetButton(new Rectangle(108, 50, 94, 26), "Quả Cherry", "Cherry", Color.FromArgb(239, 68, 68),
                "Triển khai hình vẽ 2D Quả Cherry (Hình 5c), sau đó bấm [Tạo Khối 3D] ngay bên dưới!");
            CreatePresetButton(new Rectangle(206, 50, 84, 26), "Con Rắn", "Snake", Color.FromArgb(34, 197, 94),
                "Triển khai hình vẽ 2D Con Rắn (Hình 5a), sau đó bấm [Tạo Khối 3D] ngay bên dưới!");

            Button btnPopupSphere = CreateRibbonButton(_floatingRightClickToolbar, new Rectangle(294, 50, 88, 26), IconType.Circle, "Khối Cầu", ButtonVariant.Default,
                "Triển khai hình tròn 2D (Khối Cầu), bấm [Tạo Khối 3D] để dựng thành Khối Cầu 3D");
            btnPopupSphere.Click += (s, e) => DeployPresetAs2DSketch("Sphere", Color.FromArgb(244, 162, 97), "Khối Cầu");

            Button btnPopupCube = CreateRibbonButton(_floatingRightClickToolbar, new Rectangle(386, 50, 88, 26), IconType.Rectangle, "Khối Hộp", ButtonVariant.Default,
                "Triển khai hình vuông 2D (Khối Hộp), bấm [Tạo Khối 3D] để dựng thành Khối Hộp 3D");
            btnPopupCube.Click += (s, e) => DeployPresetAs2DSketch("Cube", Color.FromArgb(99, 179, 237), "Khối Hộp");

            Button btnPopupTri = CreateRibbonButton(_floatingRightClickToolbar, new Rectangle(12, 79, 150, 26), IconType.Triangle, "Tam Giác", ButtonVariant.Default,
                "Triển khai Tam Giác 2D, bấm [Tạo Khối 3D] để dựng thành Khối Chóp 3D");
            btnPopupTri.Click += (s, e) => DeployPresetAs2DSketch("Triangle", Color.FromArgb(16, 185, 129), "Tam Giác");

            Button btnPopupStar = CreateRibbonButton(_floatingRightClickToolbar, new Rectangle(167, 79, 150, 26), IconType.Star, "Ngôi Sao", ButtonVariant.Default,
                "Triển khai Ngôi Sao 5 cánh 2D, bấm [Tạo Khối 3D] để dựng thành Khối Ngôi Sao 3D vát mặt");
            btnPopupStar.Click += (s, e) => DeployPresetAs2DSketch("Star", Color.FromArgb(245, 158, 11), "Ngôi Sao");

            Button btnPopupTrap = CreateRibbonButton(_floatingRightClickToolbar, new Rectangle(322, 79, 152, 26), IconType.Trapezoid, "Hình Thang", ButtonVariant.Default,
                "Triển khai Hình Thang Cân 2D, bấm [Tạo Khối 3D] để dựng thành Khối Hình Thang / Chóp Cụt 3D");
            btnPopupTrap.Click += (s, e) => DeployPresetAs2DSketch("Trapezoid", Color.FromArgb(139, 92, 246), "Hình Thang");

            // --- Khu vực 2: THUẬT TOÁN 3D, CHUYỂN 2D, DI CHUYỂN & TỌA ĐỘ ---
            _btnApplyInflate3D = CreateRibbonButton(_floatingRightClickToolbar, new Rectangle(12, 130, 114, 28), IconType.Cube3D, "Tạo Khối 3D", ButtonVariant.Primary,
                "Chuyển nét phác thảo 2D khép kín → Khối 3D (Mục 5.1: CDT + Pruning + Oval)");
            _btnApplyInflate3D.Click += (s, e) => { DismissContextToolbarIfUnpinned(); ApplyInflate3DFromSketch(); };

            _btnConvert3DTo2D = CreateRibbonButton(_floatingRightClickToolbar, new Rectangle(130, 130, 110, 28), IconType.Convert3DTo2D, "3D → 2D [D]", ButtonVariant.Accent,
                "Chuyển khối 3D đang chọn về lại trạng thái hình vẽ phác thảo 2D (Phím D). Giữ Shift để chuyển TẤT CẢ khối 3D về 2D!");
            _btnConvert3DTo2D.Click += (s, e) => { DismissContextToolbarIfUnpinned(); ApplyConvert3DTo2D(); };

            _btnApplyPaint3D = CreateRibbonButton(_floatingRightClickToolbar, new Rectangle(244, 130, 112, 28), IconType.Rename, "Dán Nét 3D", ButtonVariant.Default,
                "Chiếu nét 2D bám sát từng cạnh tam giác bề mặt 3D & chặn nếp gấp khuất (TV2-06); Shift+Click để tạo Gờ Sắc 3D (TV2-10)");
            _btnApplyPaint3D.Click += (s, e) => { DismissContextToolbarIfUnpinned(); ApplySurfacePaintFromSketch(); };

            _btnApplyFillColor3D = CreateRibbonButton(_floatingRightClickToolbar, new Rectangle(360, 130, 114, 28), IconType.ColorPalette, "Tô Vùng 3D", ButtonVariant.Default,
                "Tô màu các mặt tam giác bên trong Vòng chọn đỏ (hoặc nét khoanh 2D khép kín) bằng Màu bút (Phím F)");
            _btnApplyFillColor3D.Click += (s, e) => { DismissContextToolbarIfUnpinned(); ApplyFillRegionFromSketch(); };

            _btnApplyBaseRing3D = CreateRibbonButton(_floatingRightClickToolbar, new Rectangle(12, 162, 114, 28), IconType.Circle, "Đặt Vòng Đế", ButtonVariant.Default,
                "Lấy nét 2D khép kín trên mặt khối → Chiếu thành Vòng Đế đỏ (ActiveBaseRing) để chuẩn bị Đùn/Khoét/Làm mượt");
            _btnApplyBaseRing3D.Click += (s, e) => { DismissContextToolbarIfUnpinned(); ApplySetBaseRingFromSketch(); };

            _btnApplyExtrude3D = CreateRibbonButton(_floatingRightClickToolbar, new Rectangle(130, 162, 110, 28), IconType.Arrows, "Đùn / Khoét", ButtonVariant.Accent,
                "Từ Vòng Đế đỏ + nét vòm 2D → Đùn liền khối RMF (hoặc Khoét lõm 2 con trỏ - TV2-07). Giữ Shift khi bấm để Đùn thành khối rời!");
            _btnApplyExtrude3D.Click += (s, e) => { DismissContextToolbarIfUnpinned(); ApplyExtrudeOrCavityFromSketch(); };

            _btnApplyCut3D = CreateRibbonButton(_floatingRightClickToolbar, new Rectangle(244, 162, 112, 28), IconType.Scissors, "Cắt Khối 3D", ButtonVariant.Danger,
                "Dùng đường cắt 2D trong bộ đệm (tự động nhận diện Cắt Xuyên hoặc Cắn Cục Bộ Hình 8) & đóng nắp Steiner-CDT (TV2-08)");
            _btnApplyCut3D.Click += (s, e) => { DismissContextToolbarIfUnpinned(); ApplyCut3DFromSketch(); };

            _btnApplyBezierSmooth3D = CreateRibbonButton(_floatingRightClickToolbar, new Rectangle(360, 162, 114, 28), IconType.Filter, "Mượt Bezier", ButtonVariant.Default,
                "Xóa lỗ nhăn cũ & đắp lưới Steiner-CDT + vòm Cubic Bezier khớp tiếp tuyến mặt ngoài (TV2-09 Hình 10 & 21)");
            _btnApplyBezierSmooth3D.Click += (s, e) => { DismissContextToolbarIfUnpinned(); ApplyBezierSmoothFromSketch(); };

            _btnApplyBend3D = CreateRibbonButton(_floatingRightClickToolbar, new Rectangle(12, 194, 148, 28), IconType.Bezier, "Uốn Khối 3D", ButtonVariant.Default,
                "Hỗ trợ 1 nét (Auto-Spine Bend) hoặc 2 nét (Reference → Target) để uốn khối (TV2-10). Giữ Shift khi bấm để Xoắn 3D (Twist)!");
            _btnApplyBend3D.Click += (s, e) => { DismissContextToolbarIfUnpinned(); ApplyBend3DFromSketch(); };

            _btnPopupMove3D = CreateRibbonButton(_floatingRightClickToolbar, new Rectangle(166, 194, 150, 28), IconType.Arrows, "Di Chuyển [F1]", ButtonVariant.Default,
                "Chuyển đổi giữa Vẽ và Di chuyển vật thể 3D/2D (Phím F1)");
            _btnPopupMove3D.Click += (s, e) => { DismissContextToolbarIfUnpinned(); ToggleMove3DMode(); };

            _btnManualCoords = CreateRibbonButton(_floatingRightClickToolbar, new Rectangle(322, 194, 152, 28), IconType.Axes3D, "Nhập Tọa Độ [T]", ButtonVariant.Default,
                "Bật / Tắt bảng Nhập thủ công Tọa độ tâm O(X, Y, Z) và Góc xoay trục (Rx°, Ry°, Rz°) (Phím T)");
            _btnManualCoords.Click += (s, e) => { DismissContextToolbarIfUnpinned(); ToggleManualCoordPanel(focusFirstBox: true); };

            // --- Khu vực 3: MINH HỌA BƯỚC THUẬT TOÁN (0–7), TÁI LƯỚI & ĐO BENCHMARK ---
            AddStepViewButton(new Rectangle(12, 248, 89, 25), "0. Khối 3D", TeddyAlgorithmStepView.Final3DModel,
                "Hiển thị mô hình 3D hoàn chỉnh sau khi khâu lưới và làm mịn (Phím 0)");
            AddStepViewButton(new Rectangle(105, 248, 89, 25), "1. Đa giác", TeddyAlgorithmStepView.Step1_InitialPolygon2D,
                "Hình 13a: Đa giác phẳng 2D với các cạnh biên có độ dài đều nhau (Phím 1)");
            AddStepViewButton(new Rectangle(198, 248, 89, 25), "2. CDT", TeddyAlgorithmStepView.Step2_CDT_T_S_J,
                "Hình 13b: Lưới CDT & Phân loại tam giác Terminal (T), Sleeve (S), Junction (J) (Phím 2)");
            AddStepViewButton(new Rectangle(291, 248, 89, 25), "3. Trục thô", TeddyAlgorithmStepView.Step3_RawChordalAxis,
                "Hình 13c: Trục Chordal Axis thô trước khi cắt tỉa nhánh phụ (Phím 3)");
            AddStepViewButton(new Rectangle(384, 248, 90, 25), "4. Spine", TeddyAlgorithmStepView.Step4_PruningAndSpine,
                "Hình 13e-f & Hình 14: Cắt tỉa nửa đường tròn (Pruning) và rút trích trục Spine (Phím 4)");

            AddStepViewButton(new Rectangle(12, 277, 89, 25), "5. Oval 3D", TeddyAlgorithmStepView.Step5_QuarterOvalRibs3D,
                "Hình 15b-c: Nâng cao độ Z cho Spine & cung 1/4 elip sin/cos (Phím 5)");
            AddStepViewButton(new Rectangle(105, 277, 89, 25), "6. Đùn 17-18", TeddyAlgorithmStepView.Step6_ExtrusionTwoPointer3D,
                "Hình 17–19: Mặt phẳng chiếu Ring-Normal, quét 2 con trỏ L↔R & lát cắt RMF (Phím 6)");
            AddStepViewButton(new Rectangle(198, 277, 89, 25), "7. Bezier 21", TeddyAlgorithmStepView.Step7_BezierHoleSmoothing3D,
                "Hình 10 & 21: Xóa lỗ, lưới Steiner-CDT & vòm Cubic Bezier khớp tiếp tuyến (Phím 7)");

            Button btnRemesh = CreateRibbonButton(_floatingRightClickToolbar, new Rectangle(291, 277, 89, 25), IconType.Filter, "Tái lưới", ButtonVariant.Default,
                "Tái chia lưới đẳng hướng bảo toàn đa tạp 4 pha (Split / Link-Collapse / Valence Flip / Taubin - TV1-09)");
            btnRemesh.Click += (s, e) => { DismissContextToolbarIfUnpinned(); ApplyIsotropicRemeshOnActiveMesh(); };

            Button btnBenchmark = CreateRibbonButton(_floatingRightClickToolbar, new Rectangle(384, 277, 90, 25), IconType.Star, "Đo [B]", ButtonVariant.Default,
                "Bật/tắt Thẻ Benchmark Hình học 3D & Kiểm định Euler V-E+F=2 (Phím B - TV3-09)");
            btnBenchmark.Click += (s, e) => ToggleBenchmarkOverlay();

            SetAlgorithmStepView(TeddyAlgorithmStepView.Final3DModel);

            // =========================================================================
            // 2. THANH TRẠNG THÁI PHÍA DƯỚI (STATUS BAR)
            // =========================================================================
            _panelStatusBar = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 30,
                BackColor = UITheme.BgStatusBar
            };
            _panelStatusBar.Paint += (s, e) =>
            {
                using Pen topBorder = new Pen(UITheme.BorderDefault, 1f);
                e.Graphics.DrawLine(topBorder, 0, 0, _panelStatusBar.Width, 0);
            };

            _lblModeBadge = new Label
            {
                AutoSize = false,
                Location = new Point(10, 4),
                Size = new Size(165, 22),
                TextAlign = ContentAlignment.MiddleCenter,
                Font = UITheme.FontSmallBold,
                BackColor = UITheme.AccentPrimary,
                ForeColor = Color.White,
                Text = "2D SKETCH MODE"
            };
            _panelStatusBar.Controls.Add(_lblModeBadge);

            _lblStatusText = new Label
            {
                AutoSize = false,
                Location = new Point(184, 2),
                Size = new Size(820, 26),
                TextAlign = ContentAlignment.MiddleLeft,
                Font = UITheme.FontSmall,
                ForeColor = UITheme.TextPrimary,
                Text = ""
            };
            _panelStatusBar.Controls.Add(_lblStatusText);

            _lblMeshStats = new Label
            {
                Dock = DockStyle.Right,
                AutoSize = false,
                Width = 340,
                TextAlign = ContentAlignment.MiddleRight,
                Padding = new Padding(0, 0, 12, 0),
                Font = UITheme.FontMono,
                ForeColor = UITheme.TextSecondary,
                Cursor = Cursors.Hand,
                Text = "Nét 2D: 0 | Khối 3D: 0"
            };
            _lblMeshStats.Click += (s, e) => ToggleBenchmarkOverlay();
            _toolTip.SetToolTip(_lblMeshStats, "Bấm (hoặc nhấn phím B) để bật/tắt Thẻ Benchmark Hình học & Kiểm định Euler V-E+F=2");
            _panelStatusBar.Controls.Add(_lblMeshStats);

            // =========================================================================
            // 3. KHUNG VIEWPORT 3D + LỚP PHÁC THẢO 2D TRONG SUỐT ĐÈ BÊN TRÊN
            // =========================================================================
            _viewportPanel = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = UITheme.BgWorkspace,
                Cursor = Cursors.Cross
            };
            typeof(Panel).InvokeMember("DoubleBuffered",
                System.Reflection.BindingFlags.SetProperty | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic,
                null, _viewportPanel, new object[] { true });

            _viewportPanel.Paint += ViewportPanel_Paint;
            _viewportPanel.MouseDown += ViewportPanel_MouseDown;
            _viewportPanel.MouseMove += ViewportPanel_MouseMove;
            _viewportPanel.MouseUp += ViewportPanel_MouseUp;
            _viewportPanel.MouseEnter += (s, e) => { _isMouseInViewport = true; _viewportPanel.Invalidate(); };
            _viewportPanel.MouseLeave += (s, e) =>
            {
                _isMouseInViewport = false;
                _hoveredGizmoAxis = TeddyAxisSnapView.None;
                _hoveredWorldAxisHandle = TeddyAxisDragHandle.None;
                _viewportPanel.Invalidate();
            };
            this.MouseWheel += ViewportPanel_MouseWheel;
            _viewportPanel.Resize += (s, e) =>
            {
                if (_manualCoordPanel != null && !_manualCoordUserMovedPanel)
                {
                    PositionManualCoordPanelDefault();
                }
            };

            InitializeManualCoordinatePanel();
            _viewportPanel.Controls.Add(_manualCoordPanel);
            _viewportPanel.Controls.Add(_floatingRightClickToolbar);

            this.Controls.Add(_viewportPanel);
            this.Controls.Add(_panelTopRibbon);
            this.Controls.Add(_panelStatusBar);
        }

        private void FloatingRightClickToolbar_Paint(object? sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(UITheme.BgRibbonGroup);

            TextRenderer.DrawText(g, "MẪU HÌNH 2D (BẤM ĐỂ TRIỂN KHAI PHÁC THẢO):", UITheme.FontGroupHeader,
                new Point(12, 34), UITheme.TextSecondary);

            using (Pen divPen = new Pen(UITheme.BorderSubtle, 1f))
            {
                g.DrawLine(divPen, 10, 111, _floatingRightClickToolbar.Width - 10, 111);
                g.DrawLine(divPen, 10, 229, _floatingRightClickToolbar.Width - 10, 229);
            }

            TextRenderer.DrawText(g, "THUẬT TOÁN 3D, CHUYỂN 2D, DI CHUYỂN & TỌA ĐỘ:", UITheme.FontGroupHeader,
                new Point(12, 114), UITheme.AccentPrimary);

            TextRenderer.DrawText(g, "MINH HỌA BƯỚC THUẬT TOÁN (0–7) & KIỂM ĐỊNH:", UITheme.FontGroupHeader,
                new Point(12, 232), UITheme.TextSecondary);

            using (Pen borderPen = new Pen(UITheme.BorderFocus, 1.5f))
            {
                g.DrawRectangle(borderPen, 0, 0, _floatingRightClickToolbar.Width - 1, _floatingRightClickToolbar.Height - 1);
            }
        }

        private void ShowFloatingRightClickToolbar(Point viewportPt)
        {
            if (_floatingRightClickToolbar == null) return;

            int maxX = Math.Max(8, _viewportPanel.ClientSize.Width - _floatingRightClickToolbar.Width - 8);
            int maxY = Math.Max(8, _viewportPanel.ClientSize.Height - _floatingRightClickToolbar.Height - 8);
            int x = Math.Clamp(viewportPt.X + 10, 8, maxX);
            int y = Math.Clamp(viewportPt.Y + 10, 8, maxY);

            _floatingRightClickToolbar.Location = new Point(x, y);
            _floatingRightClickToolbar.Visible = true;
            _floatingRightClickToolbar.BringToFront();
            UpdateStatus("Đã mở Thanh Công Cụ Chuột Phải: Chọn Mẫu 2D, Thuật Toán 3D, 3D → 2D hoặc Di Chuyển (Bấm [Ghim] nếu muốn giữ cố định).");
        }

        private void HideFloatingRightClickToolbar()
        {
            if (_floatingRightClickToolbar != null && _floatingRightClickToolbar.Visible)
            {
                _floatingRightClickToolbar.Visible = false;
                _viewportPanel?.Invalidate();
            }
        }

        private void DismissContextToolbarIfUnpinned()
        {
            if (_floatingRightClickToolbar != null && _floatingRightClickToolbar.Visible && !_isContextToolbarPinned)
            {
                _floatingRightClickToolbar.Visible = false;
                _viewportPanel?.Invalidate();
            }
        }

        private void InitializeManualCoordinatePanel()
        {
            _manualCoordPanel = new Panel
            {
                Size = new Size(262, 194),
                Location = new Point(980, 154),
                BackColor = UITheme.BgRibbonGroup,
                Visible = true
            };
            typeof(Panel).InvokeMember("DoubleBuffered",
                System.Reflection.BindingFlags.SetProperty | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic,
                null, _manualCoordPanel, new object[] { true });

            _manualCoordPanel.Paint += (s, e) =>
            {
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(UITheme.BgRibbonGroup);

                TextRenderer.DrawText(g, "TỌA ĐỘ TÂM GỐC O (X, Y, Z):", UITheme.FontGroupHeader,
                    new Point(8, 59), UITheme.TextSecondary);
                TextRenderer.DrawText(g, "GÓC XOAY THEO TRỤC (Rx°, Ry°, Rz°):", UITheme.FontGroupHeader,
                    new Point(8, 108), UITheme.TextSecondary);

                using Pen borderPen = new Pen(UITheme.BorderFocus, 1.4f);
                g.DrawRectangle(borderPen, 0, 0, _manualCoordPanel.Width - 1, _manualCoordPanel.Height - 1);
            };

            Panel header = new Panel
            {
                Bounds = new Rectangle(1, 1, 260, 26),
                BackColor = UITheme.BgPanelHeader,
                Cursor = Cursors.SizeAll
            };
            header.Paint += (s, e) =>
            {
                using Pen bottom = new Pen(UITheme.BorderDefault, 1f);
                e.Graphics.DrawLine(bottom, 0, header.Height - 1, header.Width, header.Height - 1);
            };

            Label lblHeader = new Label
            {
                AutoSize = true,
                Location = new Point(8, 5),
                Font = UITheme.FontSmallBold,
                ForeColor = UITheme.TextPrimary,
                BackColor = Color.Transparent,
                Cursor = Cursors.SizeAll,
                Text = "📐 NHẬP THỦ CÔNG TRỤC TỌA ĐỘ"
            };
            header.Controls.Add(lblHeader);

            void BindDrag(Control c)
            {
                c.MouseDown += (s, e) =>
                {
                    if (e.Button == MouseButtons.Left)
                    {
                        _isDraggingManualCoordPanel = true;
                        _manualCoordDragOffset = c.PointToScreen(e.Location);
                        _manualCoordDragOffset = new Point(
                            _manualCoordDragOffset.X - _manualCoordPanel.Left,
                            _manualCoordDragOffset.Y - _manualCoordPanel.Top);
                    }
                };
                c.MouseMove += (s, e) =>
                {
                    if (_isDraggingManualCoordPanel && e.Button == MouseButtons.Left)
                    {
                        Point scr = c.PointToScreen(e.Location);
                        int nx = Math.Clamp(scr.X - _manualCoordDragOffset.X, 6, Math.Max(6, _viewportPanel.ClientSize.Width - _manualCoordPanel.Width - 6));
                        int ny = Math.Clamp(scr.Y - _manualCoordDragOffset.Y, 6, Math.Max(6, _viewportPanel.ClientSize.Height - _manualCoordPanel.Height - 6));
                        _manualCoordPanel.Location = new Point(nx, ny);
                        _manualCoordUserMovedPanel = true;
                    }
                };
                c.MouseUp += (s, e) => { _isDraggingManualCoordPanel = false; };
            }
            BindDrag(header);
            BindDrag(lblHeader);

            Button btnClose = CreateRibbonButton(header, new Rectangle(233, 2, 24, 22), IconType.None, "✕", ButtonVariant.Default,
                "Ẩn bảng nhập tọa độ (Bấm [Nhập Tọa Độ] hoặc phím T để mở lại)");
            btnClose.Click += (s, e) => ToggleManualCoordPanel();
            _manualCoordPanel.Controls.Add(header);

            _btnTargetShapeAndAxis = CreateRibbonButton(_manualCoordPanel, new Rectangle(8, 31, 121, 23), IconType.Cube3D, "Hình & Trục", ButtonVariant.Default,
                "Nhập số để dời / xoay đồng thời cả Hình đang chọn và Hệ trục 3D");
            _btnTargetShapeAndAxis.Click += (s, e) =>
            {
                _manualCoordOnlyAxes = false;
                UpdateManualCoordTargetButtons();
                SyncManualCoordInputsFromScene(force: true);
                UpdateStatus("Chế độ nhập tọa độ [Hình & Trục]: Nhập X, Y, Z và Góc xoay để dời/xoay trực tiếp hình đang chọn.");
            };

            _btnTargetAxisOnly = CreateRibbonButton(_manualCoordPanel, new Rectangle(133, 31, 121, 23), IconType.Axes3D, "Chỉ Hệ Trục", ButtonVariant.Default,
                "Nhập số để đặt riêng vị trí gốc O(X,Y,Z) & góc nghiêng của Hệ trục tọa độ 3D (hình đứng yên và sẽ xoay quanh tâm trục mới!)");
            _btnTargetAxisOnly.Click += (s, e) =>
            {
                _manualCoordOnlyAxes = true;
                UpdateManualCoordTargetButtons();
                UpdateStatus("Chế độ nhập tọa độ [Chỉ Hệ Trục]: Nhập X, Y, Z & Góc để dời/nghiêng riêng Hệ trục Oxyz (Chuột Phải sẽ xoay hình quanh tâm trục này!).");
            };

            // Hàng 1: X, Y, Z
            AddAxisColorTag(_manualCoordPanel, new Rectangle(8, 76, 20, 22), "X", Color.FromArgb(225, 29, 72));
            _numPosX = CreateCoordNumericInput(_manualCoordPanel, new Rectangle(30, 76, 54, 22), -5000, 5000, 10, "Tọa độ trục X (Đỏ)");

            AddAxisColorTag(_manualCoordPanel, new Rectangle(90, 76, 20, 22), "Y", Color.FromArgb(16, 185, 129));
            _numPosY = CreateCoordNumericInput(_manualCoordPanel, new Rectangle(112, 76, 54, 22), -5000, 5000, 10, "Tọa độ trục Y (Xanh lá)");

            AddAxisColorTag(_manualCoordPanel, new Rectangle(172, 76, 20, 22), "Z", Color.FromArgb(37, 99, 235));
            _numPosZ = CreateCoordNumericInput(_manualCoordPanel, new Rectangle(194, 76, 60, 22), -5000, 5000, 10, "Tọa độ trục Z (Xanh dương)");

            // Hàng 2: Góc xoay Rx, Ry, Rz (°)
            AddAxisColorTag(_manualCoordPanel, new Rectangle(8, 125, 22, 22), "Rx", Color.FromArgb(225, 29, 72));
            _numRotX = CreateCoordNumericInput(_manualCoordPanel, new Rectangle(32, 125, 52, 22), -360, 360, 5, "Góc xoay quanh trục X (độ)");

            AddAxisColorTag(_manualCoordPanel, new Rectangle(90, 125, 22, 22), "Ry", Color.FromArgb(16, 185, 129));
            _numRotY = CreateCoordNumericInput(_manualCoordPanel, new Rectangle(114, 125, 52, 22), -360, 360, 5, "Góc xoay quanh trục Y (độ)");

            AddAxisColorTag(_manualCoordPanel, new Rectangle(172, 125, 22, 22), "Rz", Color.FromArgb(37, 99, 235));
            _numRotZ = CreateCoordNumericInput(_manualCoordPanel, new Rectangle(196, 125, 58, 22), -360, 360, 5, "Góc xoay quanh trục Z (độ)");

            // Hàng 3: Nút Áp dụng, Về (0,0,0) & Bám tâm hình
            Button btnApply = CreateRibbonButton(_manualCoordPanel, new Rectangle(8, 158, 96, 27), IconType.None, "Áp dụng [↵]", ButtonVariant.Primary,
                "Áp dụng ngay tọa độ O(X, Y, Z) và Góc xoay vừa nhập (hoặc nhấn phím Enter trong ô số)");
            btnApply.Click += (s, e) => ApplyManualCoordinatesFromInputs(fromSpinStep: false);

            Button btnZero = CreateRibbonButton(_manualCoordPanel, new Rectangle(108, 158, 76, 27), IconType.None, "Về (0,0,0)", ButtonVariant.Default,
                "Đặt tọa độ O(0, 0, 0) và góc xoay (0°, 0°, 0°)");
            btnZero.Click += (s, e) =>
            {
                _suppressManualCoordEvents = true;
                _numPosX.Value = 0; _numPosY.Value = 0; _numPosZ.Value = 0;
                _numRotX.Value = 0; _numRotY.Value = 0; _numRotZ.Value = 0;
                _suppressManualCoordEvents = false;
                ApplyManualCoordinatesFromInputs(fromSpinStep: false);
            };

            Button btnSnapShape = CreateRibbonButton(_manualCoordPanel, new Rectangle(188, 158, 66, 27), IconType.Axes3D, "Bám tâm", ButtonVariant.Default,
                "Đồng bộ Hệ trục 3D bám trở lại đúng tâm của hình đang chọn");
            btnSnapShape.Click += (s, e) =>
            {
                if (_hasManualAxisOverride)
                {
                    PushUndoState();
                    _hasManualAxisOverride = false;
                }
                _manualCoordOnlyAxes = false;
                UpdateManualCoordTargetButtons();
                SyncCameraPivotToActiveShape();
                SyncManualCoordInputsFromScene(force: true);
                UpdateStatus("Đã đồng bộ Hệ trục Oxyz bám đúng tâm hình đang chọn.");
                _viewportPanel.Invalidate();
            };
        }

        private void AddAxisColorTag(Panel parent, Rectangle bounds, string text, Color color)
        {
            Label lbl = new Label
            {
                Bounds = bounds,
                AutoSize = false,
                TextAlign = ContentAlignment.MiddleCenter,
                Font = UITheme.FontSmallBold,
                ForeColor = Color.White,
                BackColor = color,
                Text = text
            };
            parent.Controls.Add(lbl);
        }

        private NumericUpDown CreateCoordNumericInput(Panel parent, Rectangle bounds, int minVal, int maxVal, int step, string tooltip)
        {
            var nud = new NumericUpDown
            {
                Bounds = bounds,
                Minimum = minVal,
                Maximum = maxVal,
                Increment = step,
                DecimalPlaces = 0,
                Font = UITheme.FontSmallBold,
                ForeColor = UITheme.TextPrimary,
                BackColor = UITheme.BgInput,
                TextAlign = HorizontalAlignment.Right,
                BorderStyle = BorderStyle.FixedSingle
            };
            _toolTip.SetToolTip(nud, tooltip + " — Gõ số rồi nhấn Enter, hoặc bấm mũi tên tăng/giảm trực tiếp");

            nud.ValueChanged += (s, e) =>
            {
                if (_suppressManualCoordEvents) return;
                ApplyManualCoordinatesFromInputs(fromSpinStep: true);
            };

            nud.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter)
                {
                    e.SuppressKeyPress = true;
                    CommitNumericUpDownText(nud);
                    ApplyManualCoordinatesFromInputs(fromSpinStep: false);
                }
                else if (e.KeyCode == Keys.Escape)
                {
                    e.SuppressKeyPress = true;
                    SyncManualCoordInputsFromScene(force: true);
                    _viewportPanel.Focus();
                }
            };

            parent.Controls.Add(nud);
            return nud;
        }

        private static void CommitNumericUpDownText(NumericUpDown nud)
        {
            string raw = nud.Text?.Trim() ?? "";
            if (decimal.TryParse(raw, out decimal parsed))
            {
                nud.Value = Math.Clamp(parsed, nud.Minimum, nud.Maximum);
            }
        }

        private void PositionManualCoordPanelDefault()
        {
            if (_manualCoordPanel == null || _viewportPanel == null) return;
            int x = Math.Max(8, _viewportPanel.ClientSize.Width - _manualCoordPanel.Width - 10);
            int y = Math.Clamp(154, 8, Math.Max(8, _viewportPanel.ClientSize.Height - _manualCoordPanel.Height - 8));
            _manualCoordPanel.Location = new Point(x, y);
        }

        private void ToggleManualCoordPanel(bool focusFirstBox = false)
        {
            if (_manualCoordPanel == null) return;
            bool nextVis = !_manualCoordPanel.Visible;
            if (focusFirstBox) nextVis = true;

            _manualCoordPanel.Visible = nextVis;
            if (nextVis)
            {
                if (!_manualCoordUserMovedPanel) PositionManualCoordPanelDefault();
                _manualCoordPanel.BringToFront();
                SyncManualCoordInputsFromScene(force: true);
                if (focusFirstBox)
                {
                    _numPosX.Focus();
                    _numPosX.Select(0, _numPosX.Text.Length);
                }
                UpdateStatus("Đang mở bảng Nhập thủ công Tọa độ O(X, Y, Z) & Góc xoay trục (Rx°, Ry°, Rz°).");
            }
            else
            {
                _viewportPanel.Focus();
                UpdateStatus("Đã ẩn bảng Nhập tọa độ. Nhấn [Nhập Tọa Độ] hoặc phím [T] để mở lại.");
            }
            UITheme.SetButtonSelected(_btnManualCoords, _manualCoordPanel.Visible);
        }

        private void UpdateManualCoordTargetButtons()
        {
            if (_btnTargetShapeAndAxis != null)
                UITheme.SetButtonSelected(_btnTargetShapeAndAxis, !_manualCoordOnlyAxes);
            if (_btnTargetAxisOnly != null)
                UITheme.SetButtonSelected(_btnTargetAxisOnly, _manualCoordOnlyAxes);
        }

        private static Button CreateRibbonButton(Panel parent, Rectangle bounds, IconType icon, string text, ButtonVariant variant, string tooltip, ToolTip? tt = null)
        {
            Button btn = new Button { Bounds = bounds };
            UITheme.StyleButton(btn, icon, text, variant, false, tt, tooltip);
            parent.Controls.Add(btn);
            return btn;
        }

        private Button CreateRibbonButton(Panel parent, Rectangle bounds, IconType icon, string text, ButtonVariant variant, string tooltip)
        {
            return CreateRibbonButton(parent, bounds, icon, text, variant, tooltip, _toolTip);
        }

        private void AddCutPatternButton(Rectangle bounds, IconType icon, string label, TeddyCutPattern pattern, string tooltip)
        {
            Button btn = new Button { Bounds = bounds };
            UITheme.StyleButton(btn, icon, label, ButtonVariant.Default, false, _toolTip, tooltip);
            btn.Click += (s, e) =>
            {
                _activeCutPattern = pattern;
                _sketchToolMode = Sketch2DToolMode.DrawStroke;
                Update2DToolSelection();
                UpdateCutPatternToolbarState();
                string pName = TeddyCutPatternGenerator.GetPatternDisplayName(pattern);
                UpdateStatus($"Đã chọn nét 2D mẫu [{pName}]: Kéo Chuột Trái vẽ lên vùng nhìn, rồi bấm [Cắt Khối 3D] (hoặc [Tạo Khối 3D] nếu là Tự Do).");
                _viewportPanel.Invalidate();
            };
            _panelTopRibbon.Controls.Add(btn);
            _cutPatternButtons[pattern] = btn;
        }

        private void CreatePresetButton(Rectangle bounds, string label, string presetKey, Color presetColor, string tooltip)
        {
            Button btn = new Button { Bounds = bounds };
            UITheme.StyleButton(btn, IconType.Star, label, ButtonVariant.Default, false, _toolTip, tooltip);
            btn.Click += (s, e) => DeployPresetAs2DSketch(presetKey, presetColor, label);
            _floatingRightClickToolbar.Controls.Add(btn);
        }

        private void AddStepViewButton(Rectangle bounds, string label, TeddyAlgorithmStepView step, string tooltip)
        {
            Button btn = new Button { Bounds = bounds };
            UITheme.StyleButton(btn, IconType.None, label, ButtonVariant.Default, false, _toolTip, tooltip);
            btn.Click += (s, e) => SetAlgorithmStepView(step);
            _floatingRightClickToolbar.Controls.Add(btn);
            _stepViewButtons[step] = btn;
        }

        private void PanelTopRibbon_Paint(object? sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(UITheme.BgToolbar);

            UITheme.DrawRibbonGroup(g, new Rectangle(8, 4, 479, 86), "KHỞI TẠO, HÌNH CƠ BẢN & PHÁC THẢO 2D");
            UITheme.DrawRibbonGroup(g, new Rectangle(492, 4, 286, 86), "CAMERA TRACKBALL & RENDER");
            UITheme.DrawRibbonGroup(g, new Rectangle(783, 4, 348, 86), "MẪU ĐƯỜNG CẮT 3D & HIỂN THỊ MẶT CẮT");
            UITheme.DrawRibbonGroup(g, new Rectangle(1136, 4, 138, 86), "XUẤT .OBJ & ẢNH .PNG");

            using Pen bottomLine = new Pen(UITheme.BorderDefault, 1f);
            g.DrawLine(bottomLine, 0, _panelTopRibbon.Height - 1, _panelTopRibbon.Width, _panelTopRibbon.Height - 1);
        }

        // =========================================================================
        // GIAI ĐOẠN 1: VẼ & CHỈNH SỬA PHÁC THẢO 2D (KHÔNG TỰ CHẠY 3D TRÊN MOUSEUP)
        // =========================================================================

        private void ViewportPanel_MouseDown(object? sender, MouseEventArgs e)
        {
            _mouseDownPos = e.Location;
            _currentMousePos = e.Location;
            _hasMovedSignificantly = false;
            bool isAlt = Control.ModifierKeys.HasFlag(Keys.Alt);

            if (e.Button == MouseButtons.Middle)
            {
                _camera.StartPan(e.Location);
                _viewportPanel.Cursor = Cursors.Hand;
            }
            else if (e.Button == MouseButtons.Right || (e.Button == MouseButtons.Left && isAlt))
            {
                if (_algorithmStepView == TeddyAlgorithmStepView.Final3DModel && HasVisibleMeshes())
                {
                    if (HitTestMesh(e.Location, _viewportPanel.ClientSize, out var hitRotateMesh) && hitRotateMesh != null)
                    {
                        _sketchLayer.SelectedStroke = null;
                        _selectedSurfaceLine = null;
                        _selectedMesh = hitRotateMesh;
                        UpdateDeleteButtonState();
                    }

                    var targetGroup = GetMeshGroup(_selectedMesh ?? ActiveMesh);
                    if (targetGroup.Count > 0 && ComputeMeshesBounds(targetGroup, out Vector3 rMin, out Vector3 rMax))
                    {
                        _rotatingTargetMeshes.Clear();
                        _rotatingTargetMeshes.AddRange(targetGroup);
                        _rotatingPivotWorld = _hasManualAxisOverride ? _manualAxisOriginWorld : (rMin + rMax) * 0.5f;
                        PushUndoState();
                        _isRotatingObject3D = true;
                        _rotateMoved = false;
                        _lastRotateMousePos = e.Location;
                        _viewportPanel.Cursor = Cursors.SizeAll;
                        UpdateStatus($"Đang xoay độc lập hình 3D đang chọn quanh tâm O({(int)MathF.Round(_rotatingPivotWorld.X)}, {(int)MathF.Round(_rotatingPivotWorld.Y)}, {(int)MathF.Round(_rotatingPivotWorld.Z)}) (hình khác đứng yên).");
                        _viewportPanel.Invalidate();
                        return;
                    }
                }

                SyncCameraPivotToActiveShape();
                _camera.StartRotate(e.Location);
                _viewportPanel.Cursor = Cursors.SizeAll;
            }
            else if (e.Button == MouseButtons.Left)
            {
                DismissContextToolbarIfUnpinned();

                Quaternion? activeGizmoObjRot = null;
                if (_show3DAxes &&
                    (_algorithmStepView == TeddyAlgorithmStepView.Final3DModel || _algorithmStepView == TeddyAlgorithmStepView.Step5_QuarterOvalRibs3D))
                {
                    GetActiveShapeAxesAnchor(out _, out _, out var gBounds, out Quaternion gRot,
                        _algorithmStepView == TeddyAlgorithmStepView.Step5_QuarterOvalRibs3D ? ActiveMesh : null);
                    if (gBounds.HasValue) activeGizmoObjRot = gRot;

                    if (TeddyRenderer.HitTestCornerAxisGizmo(_viewportPanel.ClientSize, _camera, e.Location, out var hitAxis, out var gizmoCard, activeGizmoObjRot) &&
                        gizmoCard.Contains(e.Location))
                    {
                        if (hitAxis != TeddyAxisSnapView.None)
                        {
                            SnapCameraToAxisView(hitAxis);
                        }
                        return;
                    }
                }

                // Kiểm tra kéo trực tiếp vào Tâm O hoặc Trục X, Y, Z (nhấp đúp vào Tâm O mở ngay ô nhập tọa độ thủ công!)
                bool isCtrl = Control.ModifierKeys.HasFlag(Keys.Control);
                if (_show3DAxes && _algorithmStepView == TeddyAlgorithmStepView.Final3DModel)
                {
                    GetActiveShapeAxesAnchor(out Vector3 hOrigin, out float hRadius, out var hBounds, out Quaternion hRot);
                    if (TeddyRenderer.HitTestWorldAxesGizmo(_viewportPanel.ClientSize, _camera, hOrigin, hRadius, e.Location, out var dragHandle, out Vector3 axisDir, hRot))
                    {
                        if (dragHandle == TeddyAxisDragHandle.FreeCenterO && e.Clicks >= 2)
                        {
                            ToggleManualCoordPanel(focusFirstBox: true);
                            return;
                        }
                        if (HasVisibleMeshes() && (hBounds.HasValue || _hasManualAxisOverride))
                        {
                            StartDraggingMesh3D(dragHandle, axisDir, e.Location);
                            return;
                        }
                    }
                }

                // Kiểm tra chế độ Di chuyển vật thể [Phím F1] hoặc giữ Ctrl + Kéo Chuột Trái
                if ((_sketchToolMode == Sketch2DToolMode.Move3DMesh || isCtrl) &&
                    _algorithmStepView == TeddyAlgorithmStepView.Final3DModel)
                {
                    if (HasVisibleMeshes() && HitTestMesh(e.Location, _viewportPanel.ClientSize, out var hitMesh) && hitMesh != null)
                    {
                        _sketchLayer.SelectedStroke = null;
                        _selectedSurfaceLine = null;
                        _selectedMesh = hitMesh;
                        UpdateDeleteButtonState();
                        StartDraggingMesh3D(TeddyAxisDragHandle.FreeCenterO, Vector3.Zero, e.Location, hitMesh);
                        return;
                    }

                    var hit2DMove = _sketchLayer.HitTest(e.Location, 20f)
                        ?? ((!HasVisibleMeshes() && _sketchLayer.HasStrokes) ? (_sketchLayer.SelectedStroke ?? _sketchLayer.Strokes[_sketchLayer.Strokes.Count - 1]) : null);
                    if (hit2DMove != null)
                    {
                        PushUndoState();
                        _sketchLayer.SelectedStroke = hit2DMove;
                        _selectedMesh = null;
                        _selectedSurfaceLine = null;
                        _isDraggingStroke2D = true;
                        _dragMoved = false;
                        _draggingTargetStroke2D = hit2DMove;
                        _lastDragMousePos = e.Location;
                        _viewportPanel.Cursor = Cursors.SizeAll;
                        UpdateDeleteButtonState();
                        UpdateStatus($"Đang di chuyển hình 2D [{hit2DMove.Label}] (Nhấn F1 để quay về chế độ Vẽ)...");
                        _viewportPanel.Invalidate();
                        return;
                    }

                    if (_sketchToolMode == Sketch2DToolMode.Move3DMesh)
                    {
                        if (HasVisibleMeshes())
                        {
                            StartDraggingMesh3D(TeddyAxisDragHandle.FreeCenterO, Vector3.Zero, e.Location);
                        }
                        else
                        {
                            UpdateStatus("Đang ở chế độ Di chuyển [F1]: Hãy kéo vào vật thể để di chuyển, hoặc nhấn [F1] để chuyển sang Vẽ 2D.");
                        }
                        return;
                    }
                }

                if (_sketchToolMode == Sketch2DToolMode.EraseStroke)
                {
                    PushUndoState();
                    _isDrawingStroke = true;
                    if (_sketchLayer.EraseAt(e.Location))
                    {
                        UpdateDeleteButtonState();
                        UpdateStatus("Đã tẩy nét phác thảo 2D.");
                    }
                    _viewportPanel.Invalidate();
                }
                else
                {
                    // Chuột Trái trực tiếp: Vẽ nét 2D vào lớp phác thảo (không cần Shift, không tự chạy 3D)
                    _isDrawingStroke = true;
                    _activeStroke.Clear();
                    _activeStroke.Add(e.Location);
                    _viewportPanel.Cursor = Cursors.Cross;
                    _viewportPanel.Invalidate();
                }
            }
        }

        private void ViewportPanel_MouseMove(object? sender, MouseEventArgs e)
        {
            _currentMousePos = e.Location;

            if (!_hasMovedSignificantly && e.Button != MouseButtons.None)
            {
                if (Math.Abs(e.X - _mouseDownPos.X) > 4 || Math.Abs(e.Y - _mouseDownPos.Y) > 4)
                {
                    _hasMovedSignificantly = true;
                    if (e.Button == MouseButtons.Right)
                    {
                        DismissContextToolbarIfUnpinned();
                    }
                }
            }

            if (_isRotatingObject3D)
            {
                UpdateRotatingObject3D(e.Location);
            }
            else if (_camera.IsInteracting)
            {
                _camera.OnMouseMove(e.Location, _viewportPanel.ClientSize);
                _viewportPanel.Invalidate();
            }
            else if (_isDraggingMesh3D && e.Button == MouseButtons.Left)
            {
                UpdateDraggingMesh3D(e.Location);
            }
            else if (_isDraggingStroke2D && e.Button == MouseButtons.Left && _draggingTargetStroke2D != null)
            {
                float dx = e.Location.X - _lastDragMousePos.X;
                float dy = e.Location.Y - _lastDragMousePos.Y;
                _lastDragMousePos = e.Location;
                if (MathF.Abs(dx) > 0.01f || MathF.Abs(dy) > 0.01f)
                {
                    _dragMoved = true;
                    for (int i = 0; i < _draggingTargetStroke2D.Points.Count; i++)
                    {
                        var pt = _draggingTargetStroke2D.Points[i];
                        _draggingTargetStroke2D.Points[i] = new PointF(pt.X + dx, pt.Y + dy);
                    }
                    SyncCameraPivotToActiveShape();
                    Vector3 p = _camera.PivotWorld;
                    UpdateStatus($"Đang di chuyển hình 2D → O({(int)MathF.Round(p.X)}, {(int)MathF.Round(p.Y)}, {(int)MathF.Round(p.Z)}) [F1: Vẽ/Di chuyển]");
                    _viewportPanel.Invalidate();
                }
            }
            else if (_isDrawingStroke && e.Button == MouseButtons.Left)
            {
                if (_sketchToolMode == Sketch2DToolMode.EraseStroke)
                {
                    if (_sketchLayer.EraseAt(e.Location))
                    {
                        UpdateDeleteButtonState();
                        _viewportPanel.Invalidate();
                    }
                    else
                    {
                        _viewportPanel.Invalidate();
                    }
                }
                else
                {
                    if (_activeStroke.Count == 0 || StrokeProcessor.Distance(_activeStroke[_activeStroke.Count - 1], e.Location) >= 2.5f)
                    {
                        _activeStroke.Add(e.Location);
                        _viewportPanel.Invalidate();
                    }
                }
            }
            else
            {
                TeddyAxisSnapView hoverAxis = TeddyAxisSnapView.None;
                TeddyAxisDragHandle hoverWorldHandle = TeddyAxisDragHandle.None;

                if (_show3DAxes &&
                    (_algorithmStepView == TeddyAlgorithmStepView.Final3DModel || _algorithmStepView == TeddyAlgorithmStepView.Step5_QuarterOvalRibs3D))
                {
                    GetActiveShapeAxesAnchor(out Vector3 hOrigin, out float hRadius, out var hBounds, out Quaternion hRot,
                        _algorithmStepView == TeddyAlgorithmStepView.Step5_QuarterOvalRibs3D ? ActiveMesh : null);
                    Quaternion? activeGizmoObjRot = hBounds.HasValue ? hRot : (Quaternion?)null;

                    TeddyRenderer.HitTestCornerAxisGizmo(_viewportPanel.ClientSize, _camera, e.Location, out hoverAxis, out _, activeGizmoObjRot);

                    if (hoverAxis == TeddyAxisSnapView.None && _algorithmStepView == TeddyAlgorithmStepView.Final3DModel && HasVisibleMeshes() && hBounds.HasValue)
                    {
                        TeddyRenderer.HitTestWorldAxesGizmo(_viewportPanel.ClientSize, _camera, hOrigin, hRadius, e.Location, out hoverWorldHandle, out _, hRot);
                    }
                }

                if (hoverAxis != TeddyAxisSnapView.None)
                {
                    _viewportPanel.Cursor = Cursors.Hand;
                }
                else if (hoverWorldHandle == TeddyAxisDragHandle.FreeCenterO)
                {
                    _viewportPanel.Cursor = Cursors.SizeAll;
                }
                else if (hoverWorldHandle != TeddyAxisDragHandle.None)
                {
                    _viewportPanel.Cursor = Cursors.Hand;
                }
                else
                {
                    _viewportPanel.Cursor = GetDefaultModeCursor();
                }

                if (hoverAxis != _hoveredGizmoAxis || hoverWorldHandle != _hoveredWorldAxisHandle)
                {
                    _hoveredGizmoAxis = hoverAxis;
                    _hoveredWorldAxisHandle = hoverWorldHandle;
                    _viewportPanel.Invalidate();
                }
                else if (_sketchToolMode == Sketch2DToolMode.EraseStroke)
                {
                    _viewportPanel.Invalidate();
                }
            }
        }

        private void ViewportPanel_MouseUp(object? sender, MouseEventArgs e)
        {
            if (_isRotatingObject3D)
            {
                FinishRotatingObject3D();
                if (e.Button == MouseButtons.Right && !_hasMovedSignificantly)
                {
                    ShowFloatingRightClickToolbar(e.Location);
                }
                return;
            }

            if (_camera.IsInteracting)
            {
                _camera.StopInteraction();
                _viewportPanel.Cursor = GetDefaultModeCursor();

                if (e.Button == MouseButtons.Right && !_hasMovedSignificantly)
                {
                    ShowFloatingRightClickToolbar(e.Location);
                }
                else if (e.Button == MouseButtons.Left && !_hasMovedSignificantly)
                {
                    HandleViewportClick(e.Location);
                    _viewportPanel.Invalidate();
                }
                return;
            }

            if (e.Button == MouseButtons.Left && _isDraggingMesh3D)
            {
                FinishDraggingMesh3D(e.Location);
                return;
            }

            if (e.Button == MouseButtons.Left && _isDraggingStroke2D)
            {
                bool moved2D = _dragMoved;
                _isDraggingStroke2D = false;
                _dragMoved = false;
                _draggingTargetStroke2D = null;
                _viewportPanel.Cursor = GetDefaultModeCursor();
                if (!moved2D)
                {
                    if (_undoStack.Count > 0) _undoStack.Pop();
                    if (!_hasMovedSignificantly) HandleViewportClick(e.Location);
                }
                else
                {
                    SyncCameraPivotToActiveShape();
                    UpdateStatus("Đã di chuyển hình 2D sang vị trí mới. Nhấn [F1] để chuyển về chế độ Vẽ.");
                }
                _viewportPanel.Invalidate();
                return;
            }

            if (e.Button == MouseButtons.Left && _isDrawingStroke)
            {
                _isDrawingStroke = false;

                if (_sketchToolMode == Sketch2DToolMode.EraseStroke)
                {
                    _viewportPanel.Invalidate();
                    return;
                }

                // Nếu click nhẹ tại chỗ (không kéo vẽ) -> Chọn nét 2D hoặc Khối 3D
                if (!_hasMovedSignificantly)
                {
                    _activeStroke.Clear();
                    HandleViewportClick(e.Location);
                    _viewportPanel.Invalidate();
                    return;
                }

                // Kéo vẽ nét 2D xong -> CHỈ LƯU VÀO LỚP PHÁC THẢO 2D, TUYỆT ĐỐI KHÔNG TỰ CHẠY 3D
                float strokeLen = StrokeProcessor.ComputePolylineLength(_activeStroke, false);
                if (_activeStroke.Count >= 2 && strokeLen >= 10f)
                {
                    PushUndoState();
                    var added = _sketchLayer.AddRawStroke(
                        _activeStroke,
                        _surfacePaintColor,
                        3.0f,
                        _activeCutPattern,
                        _cutAmplitudePx,
                        _cutPeriodCount,
                        _flipCutRemoveSide);

                    if (added != null)
                    {
                        _selectedSurfaceLine = null;
                        // Nếu vẽ nét tự do mới ở vùng trống bên ngoài khối đang chọn -> hủy chọn khối cũ để trục 3D đi theo nét mới!
                        if (added.CutPattern == TeddyCutPattern.Freehand && _selectedMesh != null && !StrokeHitsMesh(_activeStroke, _selectedMesh))
                        {
                            _selectedMesh = null;
                        }
                        UpdateDeleteButtonState();

                        if (added.IsSelfIntersecting)
                        {
                            UpdateStatus($"⚠ {added.Label} bị TỰ CẮT NHAU! Hãy tẩy/xóa nét hoặc vẽ lại đường trơn trước khi bấm [Tạo Khối 3D].");
                        }
                        else if (added.CutPattern != TeddyCutPattern.Freehand)
                        {
                            UpdateStatus($"Đã ghi nhận {added.Label} vào bộ đệm 2D. Bấm nút [Cắt Khối 3D] ở thanh dưới để thực thi phép cắt!");
                        }
                        else if (_sceneMeshes.Count == 0)
                        {
                            UpdateStatus($"Đã lưu {added.Label} vào lớp phác thảo 2D. Bấm [Tạo Khối 3D] để thổi phồng thành mô hình 3D!");
                        }
                        else
                        {
                            UpdateStatus($"Đã lưu {added.Label} vào lớp phác thảo 2D. Hãy chọn thao tác 3D: [Tạo Khối 3D], [Dán Nét 3D], [Đặt Vòng Đế], [Đùn / Khoét 3D], [Cắt Khối 3D] hoặc [Uốn Khối 3D].");
                        }
                    }
                    else
                    {
                        RestoreFromUndoWithoutRedo();
                    }
                }

                _activeStroke.Clear();
                _viewportPanel.Invalidate();
            }
        }

        private void ViewportPanel_MouseWheel(object? sender, MouseEventArgs e)
        {
            _camera.OnMouseWheel(e.Delta);
            _viewportPanel.Invalidate();
        }

        // =========================================================================
        // GIAI ĐOẠN 2: CÁC NÚT BẤM THỰC THI THUẬT TOÁN 3D TƯỜNG MINH (CLICK-TO-APPLY)
        // =========================================================================

        private SketchStroke2D? GetTargetSketchStroke()
        {
            return _sketchLayer.SelectedStroke ?? (_sketchLayer.Strokes.Count > 0 ? _sketchLayer.Strokes[_sketchLayer.Strokes.Count - 1] : null);
        }

        private void ConsumeSketchStroke(SketchStroke2D stroke)
        {
            _sketchLayer.Strokes.Remove(stroke);
            _sketchLayer.SelectedStroke = _sketchLayer.Strokes.Count > 0 ? _sketchLayer.Strokes[_sketchLayer.Strokes.Count - 1] : null;
        }

        private TeddyMesh? PickTargetMeshForStroke(IReadOnlyList<PointF> pts)
        {
            var sorted = _sceneMeshes.Where(m => !m.IsEmpty && !(m.IsCutOffPiece && _cutPieceVisibility == TeddyCutPieceVisibility.Hidden))
                                     .OrderByDescending(m => GetMeshAverageViewZ(m))
                                     .ToList();
            if (sorted.Count == 0) return null;

            if (pts != null && pts.Count > 0)
            {
                foreach (var m in sorted)
                {
                    foreach (var p in pts)
                    {
                        if (TeddyRaycaster.RaycastMesh(m, p, _camera, _viewportPanel.ClientSize, out _, out _, out _))
                            return m;
                    }
                }
            }

            return (_selectedMesh != null && !_selectedMesh.IsEmpty) ? _selectedMesh : sorted[0];
        }

    
        /// Nút 1: [Tạo Khối 3D] — Mục 5.1 & TV1-06 (Thổi phồng đồng loạt toàn bộ nét 2D hợp lệ:
        /// CDT + Oriented Semicircle Pruning + Topological Sewing + Quarter-Oval Elevation).
    
        private void ApplyInflate3DFromSketch()
        {
            var candidates = _sketchLayer.Strokes.Where(s => s.CutPattern == TeddyCutPattern.Freehand).ToList();
            if (candidates.Count == 0)
            {
                UpdateStatus("Chưa có nét phác thảo 2D nào! Hãy vẽ nét 2D hoặc triển khai hình mẫu 2D trước khi bấm [Tạo Khối 3D].");
                return;
            }

            var sw = Stopwatch.StartNew();
            PushUndoState();
            int createdCount = 0;
            int failedCount = 0;
            string lastMsg = "";
            string lastFailMsg = "";
            var consumed = new List<SketchStroke2D>();
            Size vp = _viewportPanel.ClientSize;

            foreach (var sk in candidates)
            {
                Color meshColor = sk.PresetColor ?? _modelBaseColor;

                if (sk.PresetKey == "Sphere")
                {
                    TeddyMesh sphere = CreateSphereMeshFrom2DStroke(sk.Points, vp, meshColor);
                    sphere.SourcePresetKey = "Sphere";
                    _sceneMeshes.Add(sphere);
                    _selectedMesh = sphere;
                    _selectedSurfaceLine = null;
                    createdCount++;
                    lastMsg = $"Khối Cầu 3D chuẩn tròn ({sphere.Vertices.Count} đỉnh, {sphere.Triangles.Count} mặt)";
                    consumed.Add(sk);
                    continue;
                }

                if (sk.PresetKey == "Cube")
                {
                    TeddyMesh cube = CreateCubeMeshFrom2DStroke(sk.Points, vp, meshColor);
                    cube.SourcePresetKey = "Cube";
                    cube.HasUserRotated = false;
                    _sceneMeshes.Add(cube);
                    _selectedMesh = cube;
                    _selectedSurfaceLine = null;
                    createdCount++;
                    lastMsg = "Khối Hộp 3D (Subdivided Cube)";
                    consumed.Add(sk);
                    continue;
                }

                if (sk.PresetKey == "Triangle")
                {
                    TeddyMesh pyr = CreateTriangleMeshFrom2DStroke(sk.Points, vp, meshColor);
                    pyr.SourcePresetKey = "Triangle";
                    pyr.HasUserRotated = false;
                    _sceneMeshes.Add(pyr);
                    _selectedMesh = pyr;
                    _selectedSurfaceLine = null;
                    createdCount++;
                    lastMsg = $"Khối Chóp Tam Giác 3D ({pyr.Vertices.Count} đỉnh, {pyr.Triangles.Count} mặt)";
                    consumed.Add(sk);
                    continue;
                }

                if (sk.PresetKey == "Star")
                {
                    TeddyMesh star = CreateStarMeshFrom2DStroke(sk.Points, vp, meshColor);
                    star.SourcePresetKey = "Star";
                    star.HasUserRotated = false;
                    _sceneMeshes.Add(star);
                    _selectedMesh = star;
                    _selectedSurfaceLine = null;
                    createdCount++;
                    lastMsg = $"Khối Ngôi Sao 3D đa diện vát ({star.Vertices.Count} đỉnh, {star.Triangles.Count} mặt)";
                    consumed.Add(sk);
                    continue;
                }

                if (sk.PresetKey == "Trapezoid")
                {
                    TeddyMesh trap = CreateTrapezoidMeshFrom2DStroke(sk.Points, vp, meshColor);
                    trap.SourcePresetKey = "Trapezoid";
                    trap.HasUserRotated = false;
                    _sceneMeshes.Add(trap);
                    _selectedMesh = trap;
                    _selectedSurfaceLine = null;
                    createdCount++;
                    lastMsg = $"Khối Hình Thang / Chóp Cụt 3D ({trap.Vertices.Count} đỉnh, {trap.Triangles.Count} mặt)";
                    consumed.Add(sk);
                    continue;
                }

                if (TeddyInflationEngine.TryCreateMeshFromStroke(
                    sk.Points,
                    _camera,
                    vp,
                    meshColor,
                    out TeddyMesh? created,
                    out string msg) && created != null)
                {
                    created.SourcePresetKey = sk.PresetKey;
                    if (sk.PresetKey == "TeddySilhouette" || sk.PresetKey == "Cherry" || sk.PresetKey == "Snake")
                    {
                        ApplyPresetPaintingViewAligned(created, sk.PresetKey);
                    }

                    _sceneMeshes.Add(created);
                    _selectedMesh = created;
                    _selectedSurfaceLine = null;
                    createdCount++;
                    lastMsg = msg;
                    consumed.Add(sk);
                }
                else
                {
                    failedCount++;
                    lastFailMsg = msg;
                }
            }

            if (createdCount > 0)
            {
                sw.Stop();
                _lastAlgoExecutionMs = sw.Elapsed.TotalMilliseconds;
                _lastAlgoName = "Inflate 3D";
                foreach (var c in consumed) ConsumeSketchStroke(c);
                if (_selectedMesh != null)
                {
                    _modelBaseColor = _selectedMesh.BaseColor;
                    _btnModelColor.Invalidate();
                }
                SetAlgorithmStepView(TeddyAlgorithmStepView.Final3DModel);
                SyncCameraPivotToActiveShape();
                UpdateDeleteButtonState();
                string summary = createdCount == 1
                    ? $"Đã dựng 1 khối 3D thành công ({_lastAlgoExecutionMs:F1} ms): {lastMsg}"
                    : $"Đã dựng đồng loạt {createdCount} khối 3D độc lập thành công ({_lastAlgoExecutionMs:F1} ms)!";
                if (failedCount > 0)
                    summary += $" (Bỏ qua {failedCount} nét 2D không hợp lệ: {lastFailMsg})";
                UpdateStatus(summary);
                _viewportPanel.Invalidate();
            }
            else
            {
                RestoreFromUndoWithoutRedo();
                UpdateStatus($"Không thể tạo khối 3D: {lastFailMsg}");
            }
        }

        /// <summary>
        /// Nút [3D → 2D] (Phím D): Chuyển trạng thái khối 3D đang chọn (hoặc toàn bộ khối 3D khi giữ Shift / chưa chọn riêng khối nào)
        /// ngược về lại hình vẽ phác thảo 2D khép kín trên lớp TeddySketch2DLayer.
        /// </summary>
        private void ApplyConvert3DTo2D()
        {
            if (_sceneMeshes.Count == 0 || !HasVisibleMeshes())
            {
                if (_sketchLayer.HasStrokes)
                    UpdateStatus("Các hình trên màn hình hiện đã ở trạng thái phác thảo 2D! Bấm [Tạo Khối 3D] nếu muốn dựng thành khối 3D.");
                else
                    UpdateStatus("Chưa có khối 3D nào để chuyển về trạng thái 2D!");
                return;
            }

            var visibleMeshes = _sceneMeshes
                .Where(m => !m.IsEmpty && !(m.IsCutOffPiece && _cutPieceVisibility == TeddyCutPieceVisibility.Hidden))
                .ToList();

            bool convertAll = Control.ModifierKeys.HasFlag(Keys.Shift) || _selectedMesh == null;
            List<TeddyMesh> targetsToConvert;
            if (!convertAll && _selectedMesh != null && visibleMeshes.Contains(_selectedMesh))
            {
                targetsToConvert = new List<TeddyMesh> { _selectedMesh };
            }
            else
            {
                targetsToConvert = visibleMeshes;
            }

            if (targetsToConvert.Count == 0)
                return;

            var sw = Stopwatch.StartNew();
            PushUndoState();

            int convertedMeshCount = 0;
            int createdStrokeCount = 0;
            var convertedGroupIds = new HashSet<Guid>();
            Size vp = _viewportPanel.ClientSize;

            foreach (var mesh in targetsToConvert)
            {
                var strokes2D = _sketchLayer.ConvertMeshTo2DSketchStrokes(mesh, _camera, vp);
                if (strokes2D.Count > 0)
                {
                    convertedMeshCount++;
                    createdStrokeCount += strokes2D.Count;
                    if (!mesh.IsCutOffPiece)
                        convertedGroupIds.Add(mesh.GroupId);
                    _sceneMeshes.Remove(mesh);
                }
            }

            if (convertedMeshCount > 0)
            {
                // Dọn sạch các mảnh cắt đang bị ẩn tạm (Hidden) thuộc cùng nhóm vật thể vừa chuyển về 2D
                if (_cutPieceVisibility == TeddyCutPieceVisibility.Hidden && convertedGroupIds.Count > 0)
                {
                    _sceneMeshes.RemoveAll(m => m.IsCutOffPiece && convertedGroupIds.Contains(m.GroupId));
                }

                sw.Stop();
                _lastAlgoExecutionMs = sw.Elapsed.TotalMilliseconds;
                _lastAlgoName = "Convert 3D -> 2D";

                _selectedMesh = null;
                _selectedSurfaceLine = null;
                _sketchToolMode = Sketch2DToolMode.DrawStroke;
                _activeCutPattern = TeddyCutPattern.Freehand;
                SetAlgorithmStepView(TeddyAlgorithmStepView.Final3DModel);
                Update2DToolSelection();
                UpdateCutPatternToolbarState();
                SyncCameraPivotToActiveShape();
                UpdateDeleteButtonState();

                string summary = convertedMeshCount == 1
                    ? $"Đã chuyển 1 khối 3D về trạng thái phác thảo 2D ({createdStrokeCount} nét kín — {_lastAlgoExecutionMs:F1} ms). Có thể sửa/tẩy 2D hoặc bấm [Tạo Khối 3D] để dựng lại!"
                    : $"Đã chuyển đồng loạt {convertedMeshCount} khối 3D về trạng thái phác thảo 2D ({createdStrokeCount} nét kín — {_lastAlgoExecutionMs:F1} ms)!";
                UpdateStatus(summary);
                _viewportPanel.Invalidate();
            }
            else
            {
                RestoreFromUndoWithoutRedo();
                UpdateStatus("Không thể chuyển khối 3D hiện tại về đường biên 2D.");
            }
        }

        private TeddyMesh CreateSphereMeshFrom2DStroke(IReadOnlyList<PointF> stroke2D, Size viewport, Color color)
        {
            float minX = float.MaxValue, minY = float.MaxValue;
            float maxX = float.MinValue, maxY = float.MinValue;
            foreach (var p in stroke2D)
            {
                if (p.X < minX) minX = p.X;
                if (p.Y < minY) minY = p.Y;
                if (p.X > maxX) maxX = p.X;
                if (p.Y > maxY) maxY = p.Y;
            }

            PointF center2D = new PointF((minX + maxX) * 0.5f, (minY + maxY) * 0.5f);
            Vector3 centerWorld = _camera.ScreenToWorldPoint(center2D, viewport, 0f);
            float radius = Math.Clamp(
                MathF.Max(maxX - minX, maxY - minY) * 0.5f / MathF.Max(0.35f, _camera.Zoom),
                35f,
                240f);

            var sphere = TeddyMesh.CreateSphere(radius, 32, 20);
            sphere.BaseColor = color;
            sphere.Translate(centerWorld);

            // Gắn kèm DebugInfo từ đường tròn 2D để người dùng vẫn xem được minh họa 5 bước giải thuật (Hình 13–15)
            if (TeddyInflationEngine.TryCreateMeshFromStroke(stroke2D, _camera, viewport, color, out TeddyMesh? debugRef, out _) && debugRef != null)
            {
                sphere.DebugInfo = debugRef.DebugInfo;
            }

            return sphere;
        }

        private TeddyMesh CreateCubeMeshFrom2DStroke(IReadOnlyList<PointF> stroke2D, Size viewport, Color color)
        {
            float minX = float.MaxValue, minY = float.MaxValue;
            float maxX = float.MinValue, maxY = float.MinValue;
            foreach (var p in stroke2D)
            {
                if (p.X < minX) minX = p.X;
                if (p.Y < minY) minY = p.Y;
                if (p.X > maxX) maxX = p.X;
                if (p.Y > maxY) maxY = p.Y;
            }

            PointF center2D = new PointF((minX + maxX) * 0.5f, (minY + maxY) * 0.5f);
            Vector3 centerWorld = _camera.ScreenToWorldPoint(center2D, viewport, 0f);
            float halfSize = Math.Clamp(
                MathF.Max(maxX - minX, maxY - minY) * 0.5f / MathF.Max(0.35f, _camera.Zoom),
                35f,
                220f);

            var cube = TeddyMesh.CreateCube(halfSize, 6);
            cube.BaseColor = color;
            cube.Translate(centerWorld);

            Quaternion cubeTilt = Quaternion.Normalize(
                Quaternion.Conjugate(_camera.Rotation) * Quaternion.CreateFromYawPitchRoll(0.32f, -0.22f, 0f));
            cube.SetLocalRotationAroundPivot(cubeTilt, centerWorld);
            return cube;
        }

        private TeddyMesh CreateTriangleMeshFrom2DStroke(IReadOnlyList<PointF> stroke2D, Size viewport, Color color)
        {
            Compute2DStrokeCenterAndHalfExtents(stroke2D, viewport, out Vector3 centerWorld, out float halfW, out float halfH);
            var pyr = TeddyMesh.CreatePyramid(halfW, halfH, 6);
            pyr.BaseColor = color;
            pyr.Translate(centerWorld);

            if (TeddyInflationEngine.TryCreateMeshFromStroke(stroke2D, _camera, viewport, color, out TeddyMesh? debugRef, out _) && debugRef != null)
            {
                pyr.DebugInfo = debugRef.DebugInfo;
            }

            Quaternion tilt = Quaternion.Normalize(
                Quaternion.Conjugate(_camera.Rotation) * Quaternion.CreateFromYawPitchRoll(0.35f, -0.20f, 0f));
            pyr.SetLocalRotationAroundPivot(tilt, centerWorld);
            return pyr;
        }

        private TeddyMesh CreateStarMeshFrom2DStroke(IReadOnlyList<PointF> stroke2D, Size viewport, Color color)
        {
            Compute2DStrokeCenterAndHalfExtents(stroke2D, viewport, out Vector3 centerWorld, out float halfW, out float halfH);
            float outerRadius = MathF.Max(halfW, halfH);
            var star = TeddyMesh.CreateStar3D(outerRadius, 4);
            star.BaseColor = color;
            star.Translate(centerWorld);

            if (TeddyInflationEngine.TryCreateMeshFromStroke(stroke2D, _camera, viewport, color, out TeddyMesh? debugRef, out _) && debugRef != null)
            {
                star.DebugInfo = debugRef.DebugInfo;
            }

            Quaternion tilt = Quaternion.Normalize(
                Quaternion.Conjugate(_camera.Rotation) * Quaternion.CreateFromYawPitchRoll(0.28f, -0.18f, 0f));
            star.SetLocalRotationAroundPivot(tilt, centerWorld);
            return star;
        }

        private TeddyMesh CreateTrapezoidMeshFrom2DStroke(IReadOnlyList<PointF> stroke2D, Size viewport, Color color)
        {
            Compute2DStrokeCenterAndHalfExtents(stroke2D, viewport, out Vector3 centerWorld, out float botHalfW, out float halfH);
            float topHalfW = botHalfW * 0.56f;
            float botHalfD = botHalfW * 0.78f;
            var trap = TeddyMesh.CreateTrapezoid3D(botHalfW, topHalfW, halfH, botHalfD, 6);
            trap.BaseColor = color;
            trap.Translate(centerWorld);

            if (TeddyInflationEngine.TryCreateMeshFromStroke(stroke2D, _camera, viewport, color, out TeddyMesh? debugRef, out _) && debugRef != null)
            {
                trap.DebugInfo = debugRef.DebugInfo;
            }

            Quaternion tilt = Quaternion.Normalize(
                Quaternion.Conjugate(_camera.Rotation) * Quaternion.CreateFromYawPitchRoll(0.32f, -0.22f, 0f));
            trap.SetLocalRotationAroundPivot(tilt, centerWorld);
            return trap;
        }

        private void Compute2DStrokeCenterAndHalfExtents(
            IReadOnlyList<PointF> stroke2D,
            Size viewport,
            out Vector3 centerWorld,
            out float halfWidthWorld,
            out float halfHeightWorld)
        {
            float minX = float.MaxValue, minY = float.MaxValue;
            float maxX = float.MinValue, maxY = float.MinValue;
            foreach (var p in stroke2D)
            {
                if (p.X < minX) minX = p.X;
                if (p.Y < minY) minY = p.Y;
                if (p.X > maxX) maxX = p.X;
                if (p.Y > maxY) maxY = p.Y;
            }

            PointF center2D = new PointF((minX + maxX) * 0.5f, (minY + maxY) * 0.5f);
            centerWorld = _camera.ScreenToWorldPoint(center2D, viewport, 0f);
            float zoom = MathF.Max(0.35f, _camera.Zoom);
            halfWidthWorld = Math.Clamp((maxX - minX) * 0.5f / zoom, 35f, 240f);
            halfHeightWorld = Math.Clamp((maxY - minY) * 0.5f / zoom, 35f, 240f);
        }

        private void ApplyPresetPaintingViewAligned(TeddyMesh mesh, string presetKey)
        {
            if (mesh == null || mesh.IsEmpty) return;

            bool needsAlign = MathF.Abs(_camera.Rotation.W) < 0.9999f;
            Vector3 pivot = Vector3.Zero;
            Quaternion origLocalRot = mesh.LocalRotation;

            if (needsAlign && ComputeMeshesBounds(new[] { mesh }, out Vector3 min, out Vector3 max))
            {
                pivot = (min + max) * 0.5f;
                mesh.RotateAroundPivot(_camera.Rotation, pivot);
            }

            TeddyMeshOptimizer.ApplyPaperPresetPainting(mesh, presetKey);

            if (needsAlign)
            {
                mesh.RotateAroundPivot(Quaternion.Conjugate(_camera.Rotation), pivot);
                mesh.LocalRotation = origLocalRot;
            }
        }

    
        /// Nút 2: [Dán Nét 3D] — TV2-06 & Mục 5.2 (Bounded Ray-Plane Adjacency Splicing, Fold Check & Depth-Checked Scribble Erase).
    
        private void ApplySurfacePaintFromSketch()
        {
            if (_sceneMeshes.Count == 0)
            {
                UpdateStatus("Chưa có khối 3D nào trong không gian. Hãy vẽ/triển khai hình 2D rồi bấm [Tạo Khối 3D] trước!");
                return;
            }

            var sketch = GetTargetSketchStroke();
            if (sketch == null || sketch.Points.Count < 2)
            {
                UpdateStatus("Hãy kéo Chuột Trái vẽ nét 2D lên bề mặt mô hình 3D (hoặc gạch zíc-zắc để xóa nét mặt trước) rồi bấm [Dán Nét 3D]!");
                return;
            }

            TeddyMesh? targetMesh = PickTargetMeshForStroke(sketch.Points);
            if (targetMesh == null)
            {
                UpdateStatus("Không tìm thấy khối 3D nằm dưới nét 2D.");
                return;
            }

            var sw = Stopwatch.StartNew();
            PushUndoState();
            bool createCrease = Control.ModifierKeys.HasFlag(Keys.Shift);
            bool ok = createCrease
                ? TeddySmoothBendOp.TryApplyCreaseStroke(targetMesh, sketch.Points, _camera, _viewportPanel.ClientSize, _surfacePaintColor, out string paintMsg)
                : TeddySurfacePaintOp.TryPaintOrDepthEraseOnSurface(targetMesh, sketch.Points, _camera, _viewportPanel.ClientSize, _surfacePaintColor, 2.8f, out _, out paintMsg);

            if (ok)
            {
                sw.Stop();
                if (createCrease) targetMesh.HasTopologyModified = true;
                _lastAlgoExecutionMs = sw.Elapsed.TotalMilliseconds;
                _lastAlgoName = createCrease ? "Crease 3D" : "Surface Paint";
                ConsumeSketchStroke(sketch);
                UpdateDeleteButtonState();
                UpdateStatus($"{paintMsg} ({_lastAlgoExecutionMs:F1} ms)");
                _viewportPanel.Invalidate();
            }
            else
            {
                RestoreFromUndoWithoutRedo();
                UpdateStatus(paintMsg);
            }
        }

    
        /// Nút 3: [Tô Vùng 3D] — Tô màu vùng mặt tam giác nằm trong Vòng Đế Đỏ hoặc nét 2D khép kín.
    
        private void ApplyFillRegionFromSketch()
        {
            if (_sceneMeshes.Count == 0)
            {
                UpdateStatus("Chưa có khối 3D nào để tô vùng!");
                return;
            }

            TeddyMesh? ringMesh = _sceneMeshes.FirstOrDefault(m => m.ActiveBaseRing != null);
            SketchStroke2D? consumedSketch = null;

            PushUndoState();

            if (ringMesh == null)
            {
                var sketch = GetTargetSketchStroke();
                if (sketch != null && sketch.Points.Count >= 6)
                {
                    TeddyMesh? target = PickTargetMeshForStroke(sketch.Points);
                    if (target != null)
                    {
                        var pts = ProjectStrokeToMeshSurface(target, sketch.Points, true);
                        if (pts.Count >= 5)
                        {
                            TeddySurfacePaintOp.SetExtrusionBaseRing(target, pts);
                            ringMesh = target;
                            consumedSketch = sketch;
                        }
                    }
                }
            }

            if (ringMesh == null || ringMesh.ActiveBaseRing == null)
            {
                RestoreFromUndoWithoutRedo();
                UpdateStatus("Hãy khoanh nét 2D khép kín trên mặt khối 3D (hoặc bấm [Đặt Vòng Đế]) trước khi bấm [Tô Vùng 3D]!");
                return;
            }

            if (TeddySmoothBendOp.TryFillColorInBaseRing(ringMesh, _surfacePaintColor, out string fillMsg))
            {
                if (consumedSketch != null) ConsumeSketchStroke(consumedSketch);
                UpdateDeleteButtonState();
                UpdateStatus(fillMsg);
                _viewportPanel.Invalidate();
            }
            else
            {
                RestoreFromUndoWithoutRedo();
                UpdateStatus(fillMsg);
            }
        }

    
        /// Nút 4: [Đặt Vòng Đế] — Chiếu nét khoanh 2D khép kín lên bề mặt khối thành ActiveBaseRing màu đỏ.
    
        private void ApplySetBaseRingFromSketch()
        {
            if (_sceneMeshes.Count == 0)
            {
                UpdateStatus("Chưa có khối 3D nào! Hãy tạo khối 3D trước.");
                return;
            }

            var sketch = GetTargetSketchStroke();
            if (sketch == null || sketch.Points.Count < 4)
            {
                UpdateStatus("Hãy kéo Chuột Trái khoanh một vòng tròn 2D trên bề mặt khối 3D, rồi bấm [Đặt Vòng Đế].");
                return;
            }

            TeddyMesh? target = PickTargetMeshForStroke(sketch.Points);
            if (target == null) return;

            var surfacePts = ProjectStrokeToMeshSurface(target, sketch.Points, closeLoop: true, out string? ringDiag);
            if (surfacePts.Count < 5)
            {
                UpdateStatus(string.IsNullOrEmpty(ringDiag)
                    ? "Vòng khoanh 2D chưa bám đủ trên bề mặt khối 3D (cần ít nhất 5 điểm chạm mặt khối)."
                    : ringDiag);
                return;
            }

            PushUndoState();
            foreach (var m in _sceneMeshes) m.ActiveBaseRing = null;
            TeddySurfacePaintOp.SetExtrusionBaseRing(target, surfacePts);
            _selectedMesh = target;
            ConsumeSketchStroke(sketch);
            UpdateDeleteButtonState();
            UpdateStatus("Đã đặt Vòng Đế Đỏ trên bề mặt! Bây giờ hãy xoay 3D nghiêng góc bằng Chuột Phải, vẽ nét vòm 2D rồi bấm [Đùn / Khoét 3D] hoặc [Mượt Bezier 3D].");
            _viewportPanel.Invalidate();
        }

    
        /// Nút 5: [Đùn / Khoét 3D] — Mục 5.3 (Two-Pointer Sweep Extrusion / Cavity từ Vòng Đế Đỏ + Nét vòm 2D).
    
        private void ApplyExtrudeOrCavityFromSketch()
        {
            if (_sceneMeshes.Count == 0)
            {
                UpdateStatus("Chưa có khối 3D nào để Đùn hoặc Khoét lõm!");
                return;
            }

            TeddyMesh? ringMesh = _sceneMeshes.FirstOrDefault(m => m.ActiveBaseRing != null);
            bool sewToParent = !Control.ModifierKeys.HasFlag(Keys.Shift);
            var sw = Stopwatch.StartNew();

            // Tiện lợi thông minh: Nếu chưa đặt Vòng Đế nhưng có đúng 2 nét 2D -> Nét #1 làm Vòng Đế, Nét #2 làm nét Đùn
            if (ringMesh == null && _sketchLayer.Strokes.Count >= 2)
            {
                var ringSketch = _sketchLayer.Strokes[_sketchLayer.Strokes.Count - 2];
                var profileSketch = _sketchLayer.Strokes[_sketchLayer.Strokes.Count - 1];
                TeddyMesh? candidate = PickTargetMeshForStroke(ringSketch.Points);
                if (candidate != null)
                {
                    var pts = ProjectStrokeToMeshSurface(candidate, ringSketch.Points, closeLoop: true);
                    if (pts.Count >= 5)
                    {
                        PushUndoState();
                        TeddySurfacePaintOp.SetExtrusionBaseRing(candidate, pts);
                        if (TeddyExtrudeCutOp.TryExtrudeOrDigFromBaseRing(
                            candidate, profileSketch.Points, _camera, _viewportPanel.ClientSize,
                            out TeddyMesh? extMesh, out string extMsg, sewToParent))
                        {
                            sw.Stop();
                            candidate.HasTopologyModified = true;
                            _lastAlgoExecutionMs = sw.Elapsed.TotalMilliseconds;
                            _lastAlgoName = "Extrude / Cavity";
                            if (extMesh != null)
                            {
                                extMesh.SourcePresetKey = candidate.SourcePresetKey;
                                extMesh.HasTopologyModified = true;
                                _sceneMeshes.Add(extMesh);
                                _selectedMesh = extMesh;
                            }
                            else
                            {
                                _selectedMesh = candidate;
                            }
                            ConsumeSketchStroke(ringSketch);
                            ConsumeSketchStroke(profileSketch);
                            UpdateDeleteButtonState();
                            UpdateStatus($"{extMsg} ({_lastAlgoExecutionMs:F1} ms)");
                            _viewportPanel.Invalidate();
                            return;
                        }
                        else
                        {
                            RestoreFromUndoWithoutRedo();
                            UpdateStatus(extMsg);
                            return;
                        }
                    }
                }
            }

            if (ringMesh == null || ringMesh.ActiveBaseRing == null)
            {
                UpdateStatus("Chưa có Vòng Đế Đỏ! Hãy khoanh vòng 2D trên mặt khối → bấm [Đặt Vòng Đế] → xoay nghiêng → vẽ nét vòm 2D → bấm [Đùn / Khoét 3D].");
                return;
            }

            var extrudeSketch = GetTargetSketchStroke();
            if (extrudeSketch == null || extrudeSketch.Points.Count < 4)
            {
                UpdateStatus("Đã có Vòng Đế Đỏ! Hãy xoay 3D nghiêng góc bằng Chuột Phải và vẽ một nét vòm 2D xuất phát từ vòng đỏ rồi bấm [Đùn / Khoét 3D].");
                return;
            }

            PushUndoState();
            if (TeddyExtrudeCutOp.TryExtrudeOrDigFromBaseRing(
                ringMesh,
                extrudeSketch.Points,
                _camera,
                _viewportPanel.ClientSize,
                out TeddyMesh? extrudedMesh,
                out string msg,
                sewToParent))
            {
                sw.Stop();
                ringMesh.HasTopologyModified = true;
                _lastAlgoExecutionMs = sw.Elapsed.TotalMilliseconds;
                _lastAlgoName = "Extrude / Cavity";
                if (extrudedMesh != null)
                {
                    extrudedMesh.SourcePresetKey = ringMesh.SourcePresetKey;
                    extrudedMesh.HasTopologyModified = true;
                    _sceneMeshes.Add(extrudedMesh);
                    _selectedMesh = extrudedMesh;
                }
                else
                {
                    _selectedMesh = ringMesh;
                }
                ConsumeSketchStroke(extrudeSketch);
                UpdateDeleteButtonState();
                UpdateStatus($"{msg} ({_lastAlgoExecutionMs:F1} ms)");
                _viewportPanel.Invalidate();
            }
            else
            {
                RestoreFromUndoWithoutRedo();
                UpdateStatus(msg);
            }
        }

    
        /// Nút 6: [Cắt Khối 3D] — Mục 5.4 (Cắt ngang vật thể 3D theo nét 2D hoặc cắt nhanh theo mẫu đang chọn).
    
        private void ApplyCut3DFromSketch()
        {
            if (_sceneMeshes.Count == 0)
            {
                UpdateStatus("Chưa có khối 3D nào để cắt! Hãy vẽ hoặc triển khai hình 2D rồi bấm [Tạo Khối 3D] trước khi cắt.");
                return;
            }

            var sketch = GetTargetSketchStroke();
            List<PointF> cutRawStroke;
            TeddyCutPattern patternToUse = _activeCutPattern;
            bool usedSketch = false;

            if (sketch != null && sketch.Points.Count >= 2)
            {
                // Nếu người dùng đã vẽ nét cắt 2D trong bộ đệm: Dùng chính nét đó (với mẫu Freehand để không biến dạng lại lần 2 nếu đã sinh mẫu)
                cutRawStroke = new List<PointF>(sketch.Points);
                patternToUse = TeddyCutPattern.Freehand;
                usedSketch = true;
            }
            else
            {
                // Nếu chưa vẽ nét 2D: Tạo đường cắt ngang chính giữa khối 3D theo mẫu đang chọn (Thẳng/Zíc-zắc/Cong/Sóng/Bậc thang/Chữ V)
                TeddyMesh refMesh = _selectedMesh ?? _sceneMeshes.First(m => !m.IsEmpty);
                cutRawStroke = TeddyCutPatternGenerator.CreateQuickHorizontalCutStroke(refMesh, _camera, _viewportPanel.ClientSize);
            }

            TeddyMesh? preferred = PickTargetMeshForStroke(cutRawStroke);
            if (preferred == null) return;

            var visibleMeshes = _sceneMeshes
                .Where(m => !m.IsEmpty && !(m.IsCutOffPiece && _cutPieceVisibility == TeddyCutPieceVisibility.Hidden))
                .ToList();

            List<TeddyMesh> candidates;
            if (usedSketch)
            {
                var uniformHitTestPts = StrokeProcessor.ResampleUniform(cutRawStroke, 10f, false);
                candidates = visibleMeshes
                    .Where(m => m.GroupId == preferred.GroupId || StrokeHitsMesh(uniformHitTestPts, m))
                    .OrderByDescending(m => m == preferred)
                    .ThenByDescending(m => GetMeshAverageViewZ(m))
                    .ToList();
                if (candidates.Count == 0) candidates.Add(preferred);
            }
            else
            {
                candidates = GetMeshGroup(preferred);
            }

            if (candidates.Count == 0) return;

            var sw = Stopwatch.StartNew();
            PushUndoState();
            int successCount = 0;
            string lastMsg = "";
            var splitAdditions = new List<TeddyMesh>();

            foreach (var mesh in candidates)
            {
                if (TeddyExtrudeCutOp.TryCutOrSplitMeshWithPattern(
                    mesh,
                    cutRawStroke,
                    patternToUse,
                    _cutAmplitudePx,
                    _cutPeriodCount,
                    _flipCutRemoveSide,
                    _cutActionMode,
                    _camera,
                    _viewportPanel.ClientSize,
                    out TeddyMesh? secondHalf,
                    out string cutMsg))
                {
                    successCount++;
                    mesh.HasTopologyModified = true;
                    lastMsg = cutMsg;
                    if (secondHalf != null)
                    {
                        secondHalf.HasTopologyModified = true;
                        splitAdditions.Add(secondHalf);
                    }
                }
                else if (string.IsNullOrEmpty(lastMsg))
                {
                    lastMsg = cutMsg;
                }
            }

            if (successCount > 0)
            {
                sw.Stop();
                _lastAlgoExecutionMs = sw.Elapsed.TotalMilliseconds;
                _lastAlgoName = "Cut / Bite 3D";
                if (splitAdditions.Count > 0)
                {
                    _sceneMeshes.AddRange(splitAdditions);
                }
                if (usedSketch && sketch != null)
                {
                    ConsumeSketchStroke(sketch);
                }
                _selectedMesh = preferred;
                _selectedSurfaceLine = null;
                SyncCameraPivotToActiveShape();
                UpdateDeleteButtonState();
                UpdateStatus($"{lastMsg} ({_lastAlgoExecutionMs:F1} ms)");
                _viewportPanel.Invalidate();
            }
            else
            {
                RestoreFromUndoWithoutRedo();
                UpdateStatus(lastMsg);
            }
        }

    
        /// Nút 7: [Mượt Bezier 3D] — Mục 5.5 (Làm mượt vùng Vòng Đế Đỏ hoặc nét khoanh 2D bằng nội suy Bezier / Taubin).
    
        private void ApplyBezierSmoothFromSketch()
        {
            if (_sceneMeshes.Count == 0)
            {
                UpdateStatus("Chưa có khối 3D nào để làm mượt!");
                return;
            }

            TeddyMesh? ringMesh = _sceneMeshes.FirstOrDefault(m => m.ActiveBaseRing != null);
            SketchStroke2D? consumedSketch = null;

            PushUndoState();

            if (ringMesh == null)
            {
                var sketch = GetTargetSketchStroke();
                if (sketch != null && sketch.Points.Count >= 6)
                {
                    TeddyMesh? target = PickTargetMeshForStroke(sketch.Points);
                    if (target != null)
                    {
                        var pts = ProjectStrokeToMeshSurface(target, sketch.Points, closeLoop: true);
                        if (pts.Count >= 5)
                        {
                            TeddySurfacePaintOp.SetExtrusionBaseRing(target, pts);
                            ringMesh = target;
                            consumedSketch = sketch;
                        }
                    }
                }
            }

            if (ringMesh != null && ringMesh.ActiveBaseRing != null)
            {
                var sw = Stopwatch.StartNew();
                if (TeddySmoothBendOp.TrySmoothRegionInBaseRing(ringMesh, out string smoothMsg))
                {
                    sw.Stop();
                    ringMesh.HasTopologyModified = true;
                    _lastAlgoExecutionMs = sw.Elapsed.TotalMilliseconds;
                    _lastAlgoName = "Bezier Smooth";
                    if (consumedSketch != null) ConsumeSketchStroke(consumedSketch);
                    _selectedMesh = ringMesh;
                    UpdateDeleteButtonState();
                    UpdateStatus($"{smoothMsg} ({_lastAlgoExecutionMs:F1} ms)");
                    _viewportPanel.Invalidate();
                    return;
                }
            }

            // Fallback: Làm mịn Taubin toàn khối nếu không khoanh vùng cụ thể
            var swFb = Stopwatch.StartNew();
            if (_selectedMesh != null)
            {
                _selectedMesh.SmoothMesh(2, 0.42f, -0.44f);
                swFb.Stop();
                _lastAlgoExecutionMs = swFb.Elapsed.TotalMilliseconds;
                _lastAlgoName = "Taubin Fairing";
                UpdateStatus($"Đã làm mịn bề mặt khối 3D đang chọn (Taubin Fairing - {_lastAlgoExecutionMs:F1} ms).");
            }
            else
            {
                foreach (var m in _sceneMeshes) m.SmoothMesh(2, 0.42f, -0.44f);
                swFb.Stop();
                _lastAlgoExecutionMs = swFb.Elapsed.TotalMilliseconds;
                _lastAlgoName = "Taubin Fairing";
                UpdateStatus($"Đã làm mịn bề mặt toàn bộ các khối 3D (Taubin Fairing - {_lastAlgoExecutionMs:F1} ms).");
            }
            _viewportPanel.Invalidate();
        }

    
        /// Nút 8: [Uốn Khối 3D] — TV2-10 & Mục 4.7/8 (1 nét Auto-Spine Bend, 2 nét Reference → Target, hoặc Shift+Click để Xoắn 3D).
    
        private void ApplyBend3DFromSketch()
        {
            if (_sceneMeshes.Count == 0)
            {
                UpdateStatus("Chưa có khối 3D nào để Uốn (Bend)!");
                return;
            }

            var bendStrokes = _sketchLayer.Strokes.Where(s => s.CutPattern == TeddyCutPattern.Freehand).ToList();
            if (bendStrokes.Count == 0)
            {
                UpdateStatus("Hãy vẽ 1 nét 2D mới (Auto-Spine Bend) hoặc 2 nét 2D (Reference → Target) trước khi bấm [Uốn Khối 3D]!");
                return;
            }

            bool isTwistMode = Control.ModifierKeys.HasFlag(Keys.Shift);
            var targetStroke = bendStrokes[bendStrokes.Count - 1];
            TeddyMesh? targetMesh = PickTargetMeshForStroke(targetStroke.Points) ?? CurrentMesh;

            var sw = Stopwatch.StartNew();
            PushUndoState();

            if (isTwistMode)
            {
                if (TeddySmoothBendOp.TryTwistMeshAlongStroke(
                    targetMesh,
                    targetStroke.Points,
                    _camera,
                    _viewportPanel.ClientSize,
                    MathF.PI * 0.65f,
                    out string twistMsg))
                {
                    sw.Stop();
                    targetMesh.HasTopologyModified = true;
                    _lastAlgoExecutionMs = sw.Elapsed.TotalMilliseconds;
                    _lastAlgoName = "Twist 3D";
                    ConsumeSketchStroke(targetStroke);
                    UpdateDeleteButtonState();
                    UpdateStatus($"{twistMsg} ({_lastAlgoExecutionMs:F1} ms)");
                    _viewportPanel.Invalidate();
                }
                else
                {
                    RestoreFromUndoWithoutRedo();
                    UpdateStatus(twistMsg);
                }
                return;
            }

            if (TeddySmoothBendOp.TryAutoSpineOrTwoStrokeBend(
                targetMesh,
                bendStrokes,
                _camera,
                _viewportPanel.ClientSize,
                out List<SketchStroke2D> consumed,
                out string bendMsg))
            {
                sw.Stop();
                targetMesh.HasTopologyModified = true;
                _lastAlgoExecutionMs = sw.Elapsed.TotalMilliseconds;
                _lastAlgoName = bendStrokes.Count == 1 ? "Auto-Spine Bend" : "Bend 3D";
                foreach (var c in consumed) ConsumeSketchStroke(c);
                UpdateDeleteButtonState();
                UpdateStatus($"{bendMsg} ({_lastAlgoExecutionMs:F1} ms)");
                _viewportPanel.Invalidate();
            }
            else
            {
                RestoreFromUndoWithoutRedo();
                UpdateStatus(bendMsg);
            }
        }

        private List<Vector3> ProjectStrokeToMeshSurface(TeddyMesh mesh, IReadOnlyList<PointF> stroke, bool closeLoop)
        {
            return ProjectStrokeToMeshSurface(mesh, stroke, closeLoop, out _);
        }

        private List<Vector3> ProjectStrokeToMeshSurface(TeddyMesh mesh, IReadOnlyList<PointF> stroke, bool closeLoop, out string? diagnostic)
        {
            var status = TeddyRaycaster.TryProjectStrokeWithRayPlaneSplicing(
                mesh,
                stroke,
                _camera,
                _viewportPanel.ClientSize,
                closeLoop,
                out List<Vector3> splicedPts,
                out _,
                out string diag);

            diagnostic = diag;

            if (status == SurfaceProjectionStatus.Success && splicedPts.Count >= 5)
            {
                // Bỏ điểm đóng trùng đầu-cuối để tương thích với các hàm đóng vòng BaseRing (vòng tự nối cuối -> đầu)
                if (closeLoop && splicedPts.Count > 5 && Vector3.Distance(splicedPts[0], splicedPts[splicedPts.Count - 1]) < 2.5f)
                {
                    splicedPts.RemoveAt(splicedPts.Count - 1);
                }
                return splicedPts;
            }

            return new List<Vector3>();
        }

        // =========================================================================
        // RENDER VIEWPORT 3D + LỚP PHÁC THẢO 2D OVERLAY
        // =========================================================================

        private void ViewportPanel_Paint(object? sender, PaintEventArgs e)
        {
            if (_algorithmStepView != TeddyAlgorithmStepView.Final3DModel && ActiveMesh != null && !ActiveMesh.IsEmpty && ActiveMesh.DebugInfo != null)
            {
                TeddyRenderer.RenderAlgorithmStep(
                    e.Graphics,
                    _viewportPanel.ClientSize,
                    ActiveMesh,
                    _camera,
                    _algorithmStepView);

                if (_show3DAxes &&
                    (_algorithmStepView == TeddyAlgorithmStepView.Step5_QuarterOvalRibs3D ||
                     _algorithmStepView == TeddyAlgorithmStepView.Step6_ExtrusionTwoPointer3D ||
                     _algorithmStepView == TeddyAlgorithmStepView.Step7_BezierHoleSmoothing3D))
                {
                    GetActiveShapeAxesAnchor(out Vector3 stepOrigin, out float stepRadius, out var stepBounds, out Quaternion stepRot, ActiveMesh);
                    TeddyRenderer.DrawWorldCoordinateAxes3D(e.Graphics, _viewportPanel.ClientSize, _camera, isOverlayOnMesh: false, stepOrigin, stepRadius, stepBounds, TeddyAxisDragHandle.None, stepRot);
                    TeddyRenderer.DrawWorldCoordinateAxes3D(e.Graphics, _viewportPanel.ClientSize, _camera, isOverlayOnMesh: true, stepOrigin, stepRadius, stepBounds, TeddyAxisDragHandle.None, stepRot);
                    TeddyRenderer.DrawCornerAxisGizmo3D(e.Graphics, _viewportPanel.ClientSize, _camera, _currentMousePos, _isMouseInViewport, out _hoveredGizmoAxis, stepBounds.HasValue ? stepRot : (Quaternion?)null);
                }
            }
            else
            {
                var visibleMeshes = _sceneMeshes
                    .Where(m => !m.IsEmpty && !(m.IsCutOffPiece && _cutPieceVisibility == TeddyCutPieceVisibility.Hidden))
                    .OrderBy(m => GetMeshAverageViewZ(m))
                    .ToList();

                if (visibleMeshes.Count == 0)
                {
                    TeddyRenderer.RenderScene(
                        e.Graphics,
                        _viewportPanel.ClientSize,
                        null,
                        _camera,
                        _renderStyle,
                        null,
                        null,
                        drawBackground: true,
                        cutPieceVisibility: _cutPieceVisibility,
                        cutSurfaceViewMode: _cutSurfaceViewMode,
                        cutFillColor: _cutFillColor);
                }
                else
                {
                    // [TV3-07] Dựng Software Z-Buffer toàn cảnh để khử nét Silhouette & nét bề mặt bị che khuất giữa nhiều khối/nhánh
                    var sharedZBuf = TeddyRenderer.BuildSceneDepthBuffer(
                        _viewportPanel.ClientSize,
                        visibleMeshes,
                        _camera,
                        _cutPieceVisibility,
                        _cutSurfaceViewMode);

                    bool isFirst = true;
                    foreach (var mesh in visibleMeshes)
                    {
                        TeddyRenderer.RenderScene(
                            e.Graphics,
                            _viewportPanel.ClientSize,
                            mesh,
                            _camera,
                            _renderStyle,
                            null,
                            null,
                            drawBackground: isFirst,
                            cutPieceVisibility: _cutPieceVisibility,
                            cutSurfaceViewMode: _cutSurfaceViewMode,
                            cutFillColor: _cutFillColor,
                            sharedDepthBuffer: sharedZBuf);
                        isFirst = false;
                    }

                    if (_selectedSurfaceLine != null)
                    {
                        DrawSelectedLineHighlight(e.Graphics, _viewportPanel.ClientSize);
                    }

                    if (_selectedMesh != null && !(_selectedMesh.IsCutOffPiece && _cutPieceVisibility == TeddyCutPieceVisibility.Hidden))
                    {
                        DrawSelectedMesh3DBoundingBox(e.Graphics, _viewportPanel.ClientSize, _selectedMesh);
                    }
                }

                if (_show3DAxes)
                {
                    GetActiveShapeAxesAnchor(out Vector3 axesOrigin, out float axesRadius, out var axesBounds, out Quaternion axesRot);
                    TeddyAxisDragHandle activeHighlight = _isDraggingMesh3D ? _activeAxisDragHandle : _hoveredWorldAxisHandle;

                    // Vẽ hệ trục 3D thu gọn riêng cho từng hình khác (không phải hình/nhóm đang chọn)
                    if (visibleMeshes.Count > 0)
                    {
                        var activeGroup = axesBounds.HasValue ? GetMeshGroup(_selectedMesh ?? ActiveMesh) : new List<TeddyMesh>();
                        Guid? activeGroupId = activeGroup.Count > 0 ? activeGroup[0].GroupId : (Guid?)null;

                        foreach (var grp in visibleMeshes.GroupBy(m => m.GroupId))
                        {
                            if (activeGroupId.HasValue && grp.Key == activeGroupId.Value) continue;
                            var grpList = grp.ToList();
                            if (ComputeMeshesBounds(grpList, out Vector3 oMin, out Vector3 oMax))
                            {
                                Vector3 oOrigin = (oMin + oMax) * 0.5f;
                                Vector3 oExt = (oMax - oMin) * 0.5f;
                                float oRadius = Math.Clamp(MathF.Max(oExt.X, MathF.Max(oExt.Y, oExt.Z)), 80f, 340f);
                                TeddyRenderer.DrawWorldCoordinateAxes3D(
                                    e.Graphics, _viewportPanel.ClientSize, _camera,
                                    isOverlayOnMesh: true,
                                    oOrigin, oRadius, (oMin, oMax),
                                    TeddyAxisDragHandle.None, grpList[0].LocalRotation,
                                    isCompactSecondary: true);
                            }
                        }
                    }

                    // Vẽ hệ trục 3D đầy đủ cho hình đang chọn / đang phác thảo
                    TeddyRenderer.DrawWorldCoordinateAxes3D(e.Graphics, _viewportPanel.ClientSize, _camera, isOverlayOnMesh: false, axesOrigin, axesRadius, axesBounds, TeddyAxisDragHandle.None, axesRot);
                    TeddyRenderer.DrawWorldCoordinateAxes3D(e.Graphics, _viewportPanel.ClientSize, _camera, isOverlayOnMesh: true, axesOrigin, axesRadius, axesBounds, activeHighlight, axesRot);
                    TeddyRenderer.DrawCornerAxisGizmo3D(e.Graphics, _viewportPanel.ClientSize, _camera, _currentMousePos, _isMouseInViewport, out _hoveredGizmoAxis, (axesBounds.HasValue || _hasManualAxisOverride) ? axesRot : (Quaternion?)null);
                }
            }

            // Vẽ đè toàn bộ Lớp Phác Thảo 2D (các nét nháp 2D + nét đang kéo + tẩy 2D) lên trên cùng khung nhìn 3D
            _sketchLayer.RenderOverlay(
                e.Graphics,
                (_isDrawingStroke && _sketchToolMode == Sketch2DToolMode.DrawStroke) ? _activeStroke : null,
                _surfacePaintColor,
                _sketchToolMode,
                _currentMousePos,
                _isMouseInViewport,
                _activeCutPattern,
                _cutAmplitudePx,
                _cutPeriodCount,
                _flipCutRemoveSide);

            // [TV3-09] Hiển thị thẻ Benchmark Hình học 3D & Euler V-E+F=2 nếu người dùng đang bật [Phím B]
            if (_showBenchmarkOverlay)
            {
                TeddyMesh? benchMesh = _selectedMesh ?? (_sceneMeshes.Count > 0 ? _sceneMeshes[_sceneMeshes.Count - 1] : null);
                TeddyRenderer.DrawBenchmarkOverlayCard(
                    e.Graphics,
                    _viewportPanel.ClientSize,
                    benchMesh,
                    _sceneMeshes.Count,
                    _lastAlgoExecutionMs,
                    _lastAlgoName);
            }
        }

        // =========================================================================
        // QUẢN LÝ TRẠNG THÁI, MẪU BÀI BÁO, UNDO/REDO & XUẤT .OBJ / .PNG
        // =========================================================================

        private void ResetToBlankScene()
        {
            if (_sceneMeshes.Count > 0 || _sketchLayer.HasStrokes || _hasManualAxisOverride)
                PushUndoState();

            _sceneMeshes.Clear();
            _sketchLayer.Clear();
            _selectedMesh = null;
            _selectedSurfaceLine = null;
            _hasManualAxisOverride = false;
            _manualAxisOriginWorld = Vector3.Zero;
            _manualAxisRotation = Quaternion.Identity;
            _camera.Reset();
            SetAlgorithmStepView(TeddyAlgorithmStepView.Final3DModel);
            UpdateDeleteButtonState();
            UpdateStatus("Đã khởi tạo không gian mới. Kéo Chuột Trái vẽ nét phác thảo 2D rồi bấm [Tạo Khối 3D]!");
            _viewportPanel.Invalidate();
        }

        private void DeployPresetAs2DSketch(string presetKey, Color presetColor, string displayName)
        {
            Size vp = _viewportPanel.ClientSize;
            if (vp.Width < 100 || vp.Height < 100) vp = new Size(1000, 560);

            PushUndoState();

            _sketchToolMode = Sketch2DToolMode.DrawStroke;
            _activeCutPattern = TeddyCutPattern.Freehand;
            _algorithmStepView = TeddyAlgorithmStepView.Final3DModel;
            foreach (var kvp in _stepViewButtons)
            {
                UITheme.SetButtonSelected(kvp.Value, kvp.Key == TeddyAlgorithmStepView.Final3DModel);
            }

            List<PointF> sampleStroke = TeddyMeshOptimizer.CreatePaperSampleStroke(presetKey, vp);
            _sketchLayer.AddPresetStroke(sampleStroke, presetColor, presetColor, presetKey, displayName, vp);

            _selectedMesh = null;
            _selectedSurfaceLine = null;
            SyncCameraPivotToActiveShape();
            Update2DToolSelection();
            UpdateCutPatternToolbarState();
            UpdateDeleteButtonState();
            UpdateStatus($"Đã triển khai hình vẽ 2D [{displayName}] (chưa dựng 3D). Bấm [Tạo Khối 3D] để chuyển thành mô hình 3D!");
            _viewportPanel.Invalidate();
        }

        private void SetAlgorithmStepView(TeddyAlgorithmStepView step)
        {
            if (step != TeddyAlgorithmStepView.Final3DModel && (CurrentMesh.IsEmpty || CurrentMesh.DebugInfo == null))
            {
                UpdateStatus("Chưa có dữ liệu minh họa cho khối đang chọn! Hãy bấm [Tạo Khối 3D] (hoặc [Đùn] / [Mượt Bezier 3D]) trước.");
                return;
            }

            _algorithmStepView = step;
            foreach (var kvp in _stepViewButtons)
            {
                UITheme.SetButtonSelected(kvp.Value, kvp.Key == step);
            }
            _viewportPanel?.Invalidate();
        }

        private void ApplyIsotropicRemeshOnActiveMesh()
        {
            TeddyMesh? target = _selectedMesh ?? (_sceneMeshes.Count > 0 ? _sceneMeshes[_sceneMeshes.Count - 1] : null);
            if (target == null || target.IsEmpty)
            {
                UpdateStatus("Chưa có khối 3D nào để Tái chia lưới đẳng hướng (Remesh - TV1-09)!");
                return;
            }

            var sw = Stopwatch.StartNew();
            PushUndoState();
            int ops = TeddyMeshOptimizer.IsotropicManifoldRemesh(target, targetEdgeLength: 0f, iterations: 1);
            sw.Stop();

            _lastAlgoExecutionMs = sw.Elapsed.TotalMilliseconds;
            _lastAlgoName = "Isotropic Remesh";
            var rep = target.ValidateManifoldAndEuler();
            target.ComputeTriangleAngleStats(out float minAng, out float avgMinAng);

            RefreshStatsLabel();
            UpdateStatus($"[TV1-09 Remesh ({_lastAlgoExecutionMs:F1} ms)] {ops} thao tác Split/Collapse/Flip | Euler χ={rep.EulerCharacteristic} ({(rep.IsClosedWatertightManifold ? "Đa tạp kín" : $"Hở {rep.BoundaryEdgeCount}")}) | Góc min {minAng:F1}° (TB {avgMinAng:F1}°).");
            _viewportPanel.Invalidate();
        }

        private void ToggleBenchmarkOverlay()
        {
            _showBenchmarkOverlay = !_showBenchmarkOverlay;
            UpdateStatus(_showBenchmarkOverlay
                ? "Đang HIỆN Thẻ Benchmark Hình học 3D (Euler V-E+F=2, Góc min, Thời gian chạy). Nhấn [B] để ẩn."
                : "Đã ẨN Thẻ Benchmark Hình học 3D. Nhấn [B] hoặc click góc phải thanh trạng thái để bật lại.");
            _viewportPanel.Invalidate();
        }

        private void SetRenderStyle(TeddyRenderStyle style)
        {
            _renderStyle = style;
            UpdateStyleButtonSelection();
            _viewportPanel.Invalidate();
        }

        private void Toggle3DAxes()
        {
            _show3DAxes = !_show3DAxes;
            UITheme.SetButtonSelected(_btnToggle3DAxes, _show3DAxes);
            if (!_show3DAxes)
            {
                _hoveredGizmoAxis = TeddyAxisSnapView.None;
                _hoveredWorldAxisHandle = TeddyAxisDragHandle.None;
            }
            UpdateStatus(_show3DAxes
                ? "Đang HIỆN Hệ Trục Tọa Độ 3D (X: Đỏ, Y: Xanh lá, Z: Xanh dương) & La bàn Trục 3D."
                : "Đã ẨN Hệ Trục Tọa Độ 3D Oxyz. Bấm lại [Trục 3D] hoặc phím [A] để bật lại.");
            _viewportPanel.Invalidate();
        }

        private void SnapCameraToAxisView(TeddyAxisSnapView snapView)
        {
            Quaternion targetViewRot;
            string desc;
            switch (snapView)
            {
                case TeddyAxisSnapView.PosX:
                    targetViewRot = Quaternion.CreateFromAxisAngle(Vector3.UnitY, -MathF.PI * 0.5f);
                    desc = "trục +X (Nhìn từ Cạnh Phải — thấy mặt phẳng YZ)";
                    break;
                case TeddyAxisSnapView.NegX:
                    targetViewRot = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI * 0.5f);
                    desc = "trục -X (Nhìn từ Cạnh Trái — thấy mặt phẳng YZ)";
                    break;
                case TeddyAxisSnapView.PosY:
                    targetViewRot = Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI * 0.5f);
                    desc = "trục +Y (Nhìn từ Trên xuống — thấy mặt phẳng XZ)";
                    break;
                case TeddyAxisSnapView.NegY:
                    targetViewRot = Quaternion.CreateFromAxisAngle(Vector3.UnitX, -MathF.PI * 0.5f);
                    desc = "trục -Y (Nhìn từ Dưới lên — thấy mặt phẳng XZ)";
                    break;
                case TeddyAxisSnapView.PosZ:
                    targetViewRot = Quaternion.Identity;
                    desc = "trục +Z (Nhìn Chính Diện — thấy mặt phẳng XY)";
                    break;
                case TeddyAxisSnapView.NegZ:
                    targetViewRot = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI);
                    desc = "trục -Z (Nhìn từ Phía Sau — thấy mặt phẳng XY)";
                    break;
                case TeddyAxisSnapView.Isometric:
                    targetViewRot = Quaternion.CreateFromYawPitchRoll(-0.55f, 0.38f, 0f);
                    desc = "góc Phối Cảnh 3D Isometric (thấy rõ cả 3 trục +X, +Y, +Z)";
                    break;
                default:
                    return;
            }

            if (_algorithmStepView == TeddyAlgorithmStepView.Final3DModel && HasVisibleMeshes())
            {
                var targetGroup = GetMeshGroup(_selectedMesh ?? ActiveMesh);
                if (targetGroup.Count > 0 && ComputeMeshesBounds(targetGroup, out Vector3 gMin, out Vector3 gMax))
                {
                    Vector3 pivot = (gMin + gMax) * 0.5f;
                    Quaternion targetLocalRot = Quaternion.Normalize(Quaternion.Conjugate(_camera.Rotation) * targetViewRot);
                    PushUndoState();
                    foreach (var m in targetGroup)
                    {
                        m.SetLocalRotationAroundPivot(targetLocalRot, pivot);
                        m.HasUserRotated = true;
                    }
                    SyncCameraPivotToActiveShape();
                    UpdateStatus($"Đã xoay độc lập hình đang chọn nhìn theo {desc} (hình khác đứng yên).");
                    _viewportPanel.Invalidate();
                    return;
                }
            }

            SyncCameraPivotToActiveShape();
            _camera.Rotation = targetViewRot;
            UpdateStatus($"Đã xoay Camera nhìn theo {desc}.");
            _viewportPanel.Invalidate();
        }

        private void ResetActiveRotationAndCamera()
        {
            if (_algorithmStepView == TeddyAlgorithmStepView.Final3DModel && HasVisibleMeshes())
            {
                int groupCount = _sceneMeshes
                    .Where(m => !m.IsEmpty && !(m.IsCutOffPiece && _cutPieceVisibility == TeddyCutPieceVisibility.Hidden))
                    .Select(m => m.GroupId)
                    .Distinct()
                    .Count();

                var targetGroup = GetMeshGroup(_selectedMesh ?? ActiveMesh);
                if (targetGroup.Count > 0 && ComputeMeshesBounds(targetGroup, out Vector3 gMin, out Vector3 gMax))
                {
                    Vector3 pivot = (gMin + gMax) * 0.5f;
                    PushUndoState();

                    if (groupCount > 1)
                    {
                        Quaternion uprightLocal = Quaternion.Normalize(Quaternion.Conjugate(_camera.Rotation));
                        foreach (var m in targetGroup)
                        {
                            m.SetLocalRotationAroundPivot(uprightLocal, pivot);
                        }
                        SyncCameraPivotToActiveShape();
                        UpdateStatus("Đã đưa hướng trục hình đang chọn về mặc định (các hình khác đứng yên).");
                        _viewportPanel.Invalidate();
                        return;
                    }

                    foreach (var m in targetGroup)
                    {
                        m.SetLocalRotationAroundPivot(Quaternion.Identity, pivot);
                    }
                }
            }

            _camera.Reset();
            SyncCameraPivotToActiveShape();
            UpdateStatus("Đã đưa hướng trục hình đang chọn & góc nhìn Camera về mặc định.");
            _viewportPanel.Invalidate();
        }

        private static bool ComputeMeshesBounds(IEnumerable<TeddyMesh> meshes, out Vector3 min, out Vector3 max)
        {
            float minX = float.MaxValue, minY = float.MaxValue, minZ = float.MaxValue;
            float maxX = float.MinValue, maxY = float.MinValue, maxZ = float.MinValue;
            bool hasVerts = false;

            foreach (var mesh in meshes)
            {
                if (mesh == null || mesh.IsEmpty || mesh.Vertices.Count == 0) continue;
                foreach (var v in mesh.Vertices)
                {
                    if (v.X < minX) minX = v.X;
                    if (v.X > maxX) maxX = v.X;
                    if (v.Y < minY) minY = v.Y;
                    if (v.Y > maxY) maxY = v.Y;
                    if (v.Z < minZ) minZ = v.Z;
                    if (v.Z > maxZ) maxZ = v.Z;
                    hasVerts = true;
                }
            }

            if (!hasVerts)
            {
                min = Vector3.Zero;
                max = Vector3.Zero;
                return false;
            }

            min = new Vector3(minX, minY, minZ);
            max = new Vector3(maxX, maxY, maxZ);
            return true;
        }

        private void SyncCameraPivotToActiveShape()
        {
            GetActiveShapeAxesAnchor(out Vector3 anchorOrigin, out _, out _);
            _camera.SetPivotKeepScreenPosition(anchorOrigin);
        }

        private bool HasVisibleMeshes()
        {
            return _sceneMeshes.Any(m => !m.IsEmpty && !(m.IsCutOffPiece && _cutPieceVisibility == TeddyCutPieceVisibility.Hidden));
        }

        private bool StrokeHitsMesh(IReadOnlyList<PointF> stroke, TeddyMesh? mesh)
        {
            if (mesh == null || mesh.IsEmpty || stroke == null || stroke.Count == 0)
                return false;

            int step = Math.Max(1, stroke.Count / 12);
            for (int i = 0; i < stroke.Count; i += step)
            {
                if (TeddyRaycaster.RaycastMesh(mesh, stroke[i], _camera, _viewportPanel.ClientSize, out _, out _, out _))
                    return true;
            }
            return TeddyRaycaster.RaycastMesh(mesh, stroke[stroke.Count - 1], _camera, _viewportPanel.ClientSize, out _, out _, out _);
        }

        private Cursor GetDefaultModeCursor()
        {
            return _sketchToolMode switch
            {
                Sketch2DToolMode.EraseStroke => Cursors.NoMove2D,
                Sketch2DToolMode.Move3DMesh => Cursors.SizeAll,
                _ => Cursors.Cross
            };
        }

        private void ToggleMove3DMode()
        {
            _sketchToolMode = _sketchToolMode == Sketch2DToolMode.Move3DMesh
                ? Sketch2DToolMode.DrawStroke
                : Sketch2DToolMode.Move3DMesh;
            Update2DToolSelection();
            UpdateStatus(_sketchToolMode == Sketch2DToolMode.Move3DMesh
                ? "Đang bật chế độ [DI CHUYỂN VẬT THỂ - F1]: Kéo Chuột Trái vào vật thể 3D/2D (hoặc trục Oxyz) để dời vị trí! Nhấn lại [F1] để Vẽ."
                : "Đã chuyển sang chế độ [VẼ 2D - F1]: Kéo Chuột Trái vẽ nét 2D mới (nhấn [F1] khi muốn di chuyển vật thể).");
            _viewportPanel.Invalidate();
        }

        private List<TeddyMesh> GetMeshGroup(TeddyMesh? seedMesh)
        {
            var visible = _sceneMeshes
                .Where(m => !m.IsEmpty && !(m.IsCutOffPiece && _cutPieceVisibility == TeddyCutPieceVisibility.Hidden))
                .ToList();
            if (visible.Count == 0) return visible;

            TeddyMesh target = (seedMesh != null && visible.Contains(seedMesh))
                ? seedMesh
                : visible[visible.Count - 1];

            return visible.Where(m => m.GroupId == target.GroupId).ToList();
        }

        private void UpdateRotatingObject3D(Point mousePos)
        {
            if (!_isRotatingObject3D || mousePos == _lastRotateMousePos || _rotatingTargetMeshes.Count == 0)
                return;

            Vector3 sp = _camera.ProjectToScreen(_rotatingPivotWorld, _viewportPanel.ClientSize);
            PointF centerScreen = new PointF(sp.X, sp.Y);
            Quaternion deltaViewRot = ComputeTrackballDelta(_lastRotateMousePos, mousePos, centerScreen, _viewportPanel.ClientSize);
            _lastRotateMousePos = mousePos;

            if (MathF.Abs(deltaViewRot.W) < 0.999999f || deltaViewRot.LengthSquared() > 0f)
            {
                Quaternion camRot = _camera.Rotation;
                Quaternion invCam = Quaternion.Conjugate(camRot);
                Quaternion deltaWorldRot = Quaternion.Normalize(invCam * deltaViewRot * camRot);

                if (MathF.Abs(deltaWorldRot.W) < 0.99999f)
                {
                    _rotateMoved = true;
                    foreach (var mesh in _rotatingTargetMeshes)
                    {
                        mesh.RotateAroundPivot(deltaWorldRot, _rotatingPivotWorld);
                        mesh.HasUserRotated = true;
                    }
                    if (_manualCoordPanel != null && _manualCoordPanel.Visible && !_hasManualAxisOverride)
                    {
                        SyncManualCoordInputsFromScene(force: false);
                    }
                    _viewportPanel.Invalidate();
                }
            }
        }

        private void FinishRotatingObject3D()
        {
            bool didRotate = _rotateMoved;
            _isRotatingObject3D = false;
            _rotateMoved = false;
            _rotatingTargetMeshes.Clear();
            _viewportPanel.Cursor = GetDefaultModeCursor();

            if (!didRotate)
            {
                if (_undoStack.Count > 0) _undoStack.Pop();
            }
            else
            {
                SyncCameraPivotToActiveShape();
                UpdateStatus("Đã xoay xong hình 3D trên trục riêng (các hình khác giữ nguyên).");
            }

            _viewportPanel.Invalidate();
        }

        private static Quaternion ComputeTrackballDelta(Point prevPt, Point currPt, PointF centerScreen, Size viewport)
        {
            if (prevPt == currPt) return Quaternion.Identity;
            float radius = MathF.Max(1f, MathF.Min(viewport.Width, viewport.Height) * 0.425f);

            Vector3 MapPt(Point pt)
            {
                float x = (pt.X - centerScreen.X) / radius;
                float y = (centerScreen.Y - pt.Y) / radius;
                float d2 = x * x + y * y;
                float z = d2 <= 0.5f ? MathF.Sqrt(1.0f - d2) : 0.5f / MathF.Sqrt(d2);
                return Vector3.Normalize(new Vector3(x, y, z));
            }

            Vector3 v1 = MapPt(prevPt);
            Vector3 v2 = MapPt(currPt);
            Vector3 axis = Vector3.Cross(v1, v2);
            float axisLen = axis.Length();
            if (axisLen <= 1e-5f) return Quaternion.Identity;

            axis /= axisLen;
            float dot = Math.Clamp(Vector3.Dot(v1, v2), -1.0f, 1.0f);
            float angle = MathF.Acos(dot) * 1.85f;
            return Quaternion.CreateFromAxisAngle(axis, angle);
        }

        private void StartDraggingMesh3D(TeddyAxisDragHandle handle, Vector3 axisDir, Point mousePos, TeddyMesh? explicitSingleMesh = null)
        {
            _draggingTargetMeshes.Clear();
            bool moveAllVisible = Control.ModifierKeys.HasFlag(Keys.Shift);

            if (moveAllVisible)
            {
                foreach (var m in _sceneMeshes)
                {
                    if (!m.IsEmpty && !(m.IsCutOffPiece && _cutPieceVisibility == TeddyCutPieceVisibility.Hidden))
                        _draggingTargetMeshes.Add(m);
                }
            }
            else if (explicitSingleMesh != null && !explicitSingleMesh.IsEmpty)
            {
                _draggingTargetMeshes.Add(explicitSingleMesh);
            }
            else
            {
                _draggingTargetMeshes.AddRange(GetMeshGroup(_selectedMesh ?? ActiveMesh));
            }

            if (_draggingTargetMeshes.Count == 0)
                return;

            PushUndoState();
            _isDraggingMesh3D = true;
            _dragMoved = false;
            _activeAxisDragHandle = handle;
            _dragAxisWorldDir = axisDir;
            _lastDragMousePos = mousePos;
            _viewportPanel.Cursor = Cursors.SizeAll;

            string axisLabel = handle switch
            {
                TeddyAxisDragHandle.AxisX => "dọc trục X (Đỏ)",
                TeddyAxisDragHandle.AxisY => "dọc trục Y (Xanh lá)",
                TeddyAxisDragHandle.AxisZ => "dọc trục Z (Xanh dương)",
                _ => "tự do theo mặt phẳng màn hình"
            };
            UpdateStatus($"Đang kéo di chuyển khối 3D {axisLabel}...");
            _viewportPanel.Invalidate();
        }

        private void UpdateDraggingMesh3D(Point mousePos)
        {
            float dx = mousePos.X - _lastDragMousePos.X;
            float dy = mousePos.Y - _lastDragMousePos.Y;
            _lastDragMousePos = mousePos;

            if (MathF.Abs(dx) < 0.01f && MathF.Abs(dy) < 0.01f)
                return;

            Vector3 deltaWorld = Vector3.Zero;
            if (_activeAxisDragHandle == TeddyAxisDragHandle.FreeCenterO)
            {
                float dvx = dx / _camera.Zoom;
                float dvy = -dy / _camera.Zoom;
                deltaWorld = Vector3.Transform(new Vector3(dvx, dvy, 0f), Quaternion.Conjugate(_camera.Rotation));
            }
            else
            {
                Vector3 viewAxis = _camera.NormalToView(_dragAxisWorldDir);
                Vector2 screenAxis = new Vector2(viewAxis.X * _camera.Zoom, -viewAxis.Y * _camera.Zoom);
                float lenSq = screenAxis.LengthSquared();
                if (lenSq >= 1e-4f)
                {
                    float t = Vector2.Dot(new Vector2(dx, dy), screenAxis) / lenSq;
                    deltaWorld = _dragAxisWorldDir * t;
                }
            }

            if (deltaWorld.LengthSquared() > 1e-7f)
            {
                _dragMoved = true;
                foreach (var mesh in _draggingTargetMeshes)
                {
                    mesh.Translate(deltaWorld);
                }

                SyncCameraPivotToActiveShape();
                Vector3 p = _camera.PivotWorld;
                UpdateStatus($"Đang di chuyển khối 3D → Tọa độ mới: O({(int)MathF.Round(p.X)}, {(int)MathF.Round(p.Y)}, {(int)MathF.Round(p.Z)})");
                _viewportPanel.Invalidate();
            }
        }

        private void FinishDraggingMesh3D(Point mousePos)
        {
            bool didMove = _dragMoved;
            var handle = _activeAxisDragHandle;

            _isDraggingMesh3D = false;
            _dragMoved = false;
            _activeAxisDragHandle = TeddyAxisDragHandle.None;
            _draggingTargetMeshes.Clear();
            _viewportPanel.Cursor = GetDefaultModeCursor();

            if (!didMove)
            {
                if (_undoStack.Count > 0) _undoStack.Pop();
                if (handle == TeddyAxisDragHandle.FreeCenterO && !_hasMovedSignificantly && _sketchToolMode == Sketch2DToolMode.Move3DMesh)
                {
                    HandleViewportClick(mousePos);
                }
            }
            else
            {
                SyncCameraPivotToActiveShape();
                Vector3 p = _camera.PivotWorld;
                UpdateStatus($"Đã di chuyển khối 3D sang vị trí mới: O({(int)MathF.Round(p.X)}, {(int)MathF.Round(p.Y)}, {(int)MathF.Round(p.Z)}). Chuột Phải để xoay quanh tâm mới!");
            }

            _viewportPanel.Invalidate();
        }

        private void GetActiveShapeAxesAnchor(
            out Vector3 originWorld,
            out float referenceRadius,
            out (Vector3 Min, Vector3 Max)? meshBounds3D,
            TeddyMesh? overrideMesh = null)
        {
            GetActiveShapeAxesAnchor(out originWorld, out referenceRadius, out meshBounds3D, out _, overrideMesh);
        }

        private void GetActiveShapeAxesAnchor(
            out Vector3 originWorld,
            out float referenceRadius,
            out (Vector3 Min, Vector3 Max)? meshBounds3D,
            out Quaternion localRotation,
            TeddyMesh? overrideMesh = null)
        {
            // Ưu tiên 0: Nếu người dùng đã nhập thủ công Hệ trục tọa độ riêng -> hiển thị đúng vị trí & góc trục thủ công!
            if (overrideMesh == null && _hasManualAxisOverride)
            {
                originWorld = _manualAxisOriginWorld;
                localRotation = _manualAxisRotation;
                meshBounds3D = null;
                if (HasVisibleMeshes())
                {
                    var grp = GetMeshGroup(_selectedMesh ?? ActiveMesh);
                    if (grp.Count > 0 && ComputeMeshesBounds(grp, out Vector3 bMin, out Vector3 bMax))
                    {
                        Vector3 ext = (bMax - bMin) * 0.5f;
                        referenceRadius = Math.Clamp(MathF.Max(ext.X, MathF.Max(ext.Y, ext.Z)), 85f, 340f);
                        return;
                    }
                }
                referenceRadius = 135f;
                return;
            }

            // Ưu tiên 1: Nếu đang kéo vẽ nét 2D mới hoặc vừa vẽ/chọn nét 2D ở tọa độ mới -> bám ngay theo nét 2D mới!
            IReadOnlyList<PointF>? activeOrSelectedStroke2D = null;
            if (overrideMesh == null && !_isDraggingMesh3D && !_isRotatingObject3D)
            {
                if (_isDrawingStroke && _sketchToolMode == Sketch2DToolMode.DrawStroke && _activeStroke.Count >= 2)
                {
                    activeOrSelectedStroke2D = _activeStroke;
                }
                else if (_sketchLayer.SelectedStroke != null && _selectedMesh == null && _sketchLayer.SelectedStroke.Points.Count >= 2)
                {
                    activeOrSelectedStroke2D = _sketchLayer.SelectedStroke.Points;
                }
            }

            if (activeOrSelectedStroke2D != null && TryComputeStroke2DAxesAnchor(activeOrSelectedStroke2D, out originWorld, out referenceRadius))
            {
                meshBounds3D = null;
                localRotation = Quaternion.Identity;
                return;
            }

            // Ưu tiên 2: Bám theo tâm & hướng trục riêng của NHÓM hình 3D đang chọn (tuyệt đối không gộp 2 hình khác nhau!)
            List<TeddyMesh>? targetMeshes = null;
            if (overrideMesh != null && !overrideMesh.IsEmpty)
            {
                targetMeshes = new List<TeddyMesh> { overrideMesh };
            }
            else if (HasVisibleMeshes())
            {
                targetMeshes = GetMeshGroup(_selectedMesh ?? ActiveMesh);
            }

            if (targetMeshes != null && targetMeshes.Count > 0 && ComputeMeshesBounds(targetMeshes, out Vector3 mMin, out Vector3 mMax))
            {
                originWorld = (mMin + mMax) * 0.5f;
                Vector3 extents = (mMax - mMin) * 0.5f;
                referenceRadius = Math.Clamp(MathF.Max(extents.X, MathF.Max(extents.Y, extents.Z)), 80f, 340f);
                meshBounds3D = (mMin, mMax);
                localRotation = targetMeshes[0].LocalRotation;
                return;
            }

            // Ưu tiên 3: Nét 2D bất kỳ còn lại trong lớp phác thảo
            if (_sketchLayer.HasStrokes)
            {
                var targetStroke = _sketchLayer.SelectedStroke ?? _sketchLayer.Strokes[_sketchLayer.Strokes.Count - 1];
                if (targetStroke.Points.Count >= 2 && TryComputeStroke2DAxesAnchor(targetStroke.Points, out originWorld, out referenceRadius))
                {
                    meshBounds3D = null;
                    localRotation = Quaternion.Identity;
                    return;
                }
            }

            // Mặc định không gian trống tại gốc (0, 0, 0)
            originWorld = Vector3.Zero;
            referenceRadius = 135f;
            meshBounds3D = null;
            localRotation = Quaternion.Identity;
        }

        private bool TryComputeStroke2DAxesAnchor(IReadOnlyList<PointF> stroke2D, out Vector3 originWorld, out float referenceRadius)
        {
            originWorld = Vector3.Zero;
            referenceRadius = 135f;
            if (stroke2D == null || stroke2D.Count < 2) return false;

            float minX = float.MaxValue, minY = float.MaxValue;
            float maxX = float.MinValue, maxY = float.MinValue;
            foreach (var p in stroke2D)
            {
                if (p.X < minX) minX = p.X;
                if (p.Y < minY) minY = p.Y;
                if (p.X > maxX) maxX = p.X;
                if (p.Y > maxY) maxY = p.Y;
            }

            PointF center2D = new PointF((minX + maxX) * 0.5f, (minY + maxY) * 0.5f);
            originWorld = _camera.ScreenToWorldPoint(center2D, _viewportPanel.ClientSize, 0f);
            float r2D = MathF.Max(maxX - minX, maxY - minY) * 0.5f / MathF.Max(0.35f, _camera.Zoom);
            referenceRadius = Math.Clamp(r2D, 85f, 320f);
            return true;
        }

        private void UpdateStyleButtonSelection()
        {
            UITheme.SetButtonSelected(_btnStylePenInk, _renderStyle == TeddyRenderStyle.PenAndInk);
            UITheme.SetButtonSelected(_btnStyleSmooth, _renderStyle == TeddyRenderStyle.SmoothShaded);
            UITheme.SetButtonSelected(_btnStyleWire, _renderStyle == TeddyRenderStyle.WireframeSpine);
        }

        private void Update2DToolSelection()
        {
            UITheme.SetButtonSelected(_btnToolDraw2D, _sketchToolMode == Sketch2DToolMode.DrawStroke);
            UITheme.SetButtonSelected(_btnToolErase2D, _sketchToolMode == Sketch2DToolMode.EraseStroke);
            if (_btnPopupMove3D != null)
            {
                UITheme.SetButtonSelected(_btnPopupMove3D, _sketchToolMode == Sketch2DToolMode.Move3DMesh);
            }
            if (_viewportPanel != null)
            {
                _viewportPanel.Cursor = GetDefaultModeCursor();
            }
        }

        private void UpdateCutPatternToolbarState()
        {
            foreach (var kvp in _cutPatternButtons)
            {
                UITheme.SetButtonSelected(kvp.Value, kvp.Key == _activeCutPattern);
            }

            if (_btnCutPieceVis != null)
            {
                if (_cutPieceVisibility == TeddyCutPieceVisibility.Visible)
                {
                    UITheme.StyleButton(_btnCutPieceVis, IconType.EyeOpen, "Phần cắt: Hiện", ButtonVariant.Accent, false,
                        _toolTip, "Đang GIỮ LẠI & HIỆN phần bị cắt. Bấm để ẨN tạm phần bị cắt khi muốn nhìn trực diện vào mặt cắt!");
                }
                else
                {
                    UITheme.StyleButton(_btnCutPieceVis, IconType.EyeClosed, "Phần cắt: Ẩn", ButtonVariant.Default, false,
                        _toolTip, "Đang ẨN tạm phần bị cắt. Bấm để HIỆN lại phần bị cắt!");
                }
            }
        }

        private void UpdateStatus(string statusMessage)
        {
            if (_sketchToolMode == Sketch2DToolMode.EraseStroke)
            {
                _lblModeBadge.Text = "2D ERASER MODE";
                _lblModeBadge.BackColor = UITheme.AccentDanger;
            }
            else if (_sketchToolMode == Sketch2DToolMode.Move3DMesh || _isDraggingMesh3D || _isDraggingStroke2D)
            {
                _lblModeBadge.Text = "DI CHUYỂN [F1]";
                _lblModeBadge.BackColor = UITheme.AccentSuccess;
            }
            else if (_activeCutPattern != TeddyCutPattern.Freehand)
            {
                _lblModeBadge.Text = $"2D CẮT: {_activeCutPattern.ToString().ToUpper()}";
                _lblModeBadge.BackColor = UITheme.AccentWarning;
            }
            else if (_sceneMeshes.Any(m => m.ActiveBaseRing != null))
            {
                _lblModeBadge.Text = "VÒNG ĐẾ ĐỎ + 2D";
                _lblModeBadge.BackColor = UITheme.AccentSecondary;
            }
            else
            {
                _lblModeBadge.Text = "VẼ 2D [F1: DỜI]";
                _lblModeBadge.BackColor = UITheme.AccentPrimary;
            }

            _lblStatusText.Text = statusMessage;
            RefreshStatsLabel();
            SyncManualCoordInputsFromScene(force: false);
        }

        private static Quaternion EulerDegreesToQuaternion(float rxDeg, float ryDeg, float rzDeg)
        {
            const float Deg2Rad = MathF.PI / 180f;
            float pitch = rxDeg * Deg2Rad;
            float yaw = ryDeg * Deg2Rad;
            float roll = rzDeg * Deg2Rad;
            return Quaternion.Normalize(Quaternion.CreateFromYawPitchRoll(yaw, pitch, roll));
        }

        private static void QuaternionToEulerDegrees(Quaternion q, out float rxDeg, out float ryDeg, out float rzDeg)
        {
            q = Quaternion.Normalize(q);
            const float Rad2Deg = 180f / MathF.PI;

            float sinPitch = 2f * (q.W * q.X - q.Y * q.Z);
            if (MathF.Abs(sinPitch) >= 0.9999f)
            {
                float pitch = MathF.CopySign(MathF.PI * 0.5f, sinPitch);
                float yaw = MathF.Atan2(2f * (q.W * q.Y - q.X * q.Z), 1f - 2f * (q.Y * q.Y + q.Z * q.Z));
                rxDeg = pitch * Rad2Deg;
                ryDeg = yaw * Rad2Deg;
                rzDeg = 0f;
            }
            else
            {
                float pitch = MathF.Asin(Math.Clamp(sinPitch, -1f, 1f));
                float yaw = MathF.Atan2(2f * (q.W * q.Y + q.X * q.Z), 1f - 2f * (q.X * q.X + q.Y * q.Y));
                float roll = MathF.Atan2(2f * (q.W * q.Z + q.X * q.Y), 1f - 2f * (q.X * q.X + q.Z * q.Z));
                rxDeg = pitch * Rad2Deg;
                ryDeg = yaw * Rad2Deg;
                rzDeg = roll * Rad2Deg;
            }
        }

        private void SyncManualCoordInputsFromScene(bool force)
        {
            if (_manualCoordPanel == null || _numPosX == null) return;
            if (!force && (_suppressManualCoordEvents || _manualCoordPanel.ContainsFocus))
                return;

            GetActiveShapeAxesAnchor(out Vector3 origin, out _, out _, out Quaternion rot);
            QuaternionToEulerDegrees(rot, out float rx, out float ry, out float rz);

            _suppressManualCoordEvents = true;
            try
            {
                _numPosX.Value = Math.Clamp((decimal)MathF.Round(origin.X), _numPosX.Minimum, _numPosX.Maximum);
                _numPosY.Value = Math.Clamp((decimal)MathF.Round(origin.Y), _numPosY.Minimum, _numPosY.Maximum);
                _numPosZ.Value = Math.Clamp((decimal)MathF.Round(origin.Z), _numPosZ.Minimum, _numPosZ.Maximum);

                _numRotX.Value = Math.Clamp((decimal)MathF.Round(rx), _numRotX.Minimum, _numRotX.Maximum);
                _numRotY.Value = Math.Clamp((decimal)MathF.Round(ry), _numRotY.Minimum, _numRotY.Maximum);
                _numRotZ.Value = Math.Clamp((decimal)MathF.Round(rz), _numRotZ.Minimum, _numRotZ.Maximum);
            }
            finally
            {
                _suppressManualCoordEvents = false;
            }
        }

        private void ApplyManualCoordinatesFromInputs(bool fromSpinStep)
        {
            if (_numPosX == null || _suppressManualCoordEvents) return;

            Vector3 targetOrigin = new Vector3(
                (float)_numPosX.Value,
                (float)_numPosY.Value,
                (float)_numPosZ.Value);

            float rx = (float)_numRotX.Value;
            float ry = (float)_numRotY.Value;
            float rz = (float)_numRotZ.Value;
            Quaternion targetRot = EulerDegreesToQuaternion(rx, ry, rz);

            bool shouldPushUndo = true;
            if (fromSpinStep)
            {
                var now = DateTime.UtcNow;
                shouldPushUndo = (now - _lastSpinUndoTime).TotalMilliseconds > 650.0;
                _lastSpinUndoTime = now;
            }

            if (!_show3DAxes)
            {
                _show3DAxes = true;
                UITheme.SetButtonSelected(_btnToggle3DAxes, true);
            }

            // Nhánh 1: Chế độ [Chỉ Hệ Trục] hoặc khi không gian đang trống (chưa có khối 3D và chưa có nét 2D)
            if (_manualCoordOnlyAxes || (!HasVisibleMeshes() && !_sketchLayer.HasStrokes))
            {
                if (shouldPushUndo) PushUndoState();
                _hasManualAxisOverride = true;
                _manualAxisOriginWorld = targetOrigin;
                _manualAxisRotation = targetRot;
                SyncCameraPivotToActiveShape();
                _lblStatusText.Text = $"Đã đặt Hệ trục 3D tại O({(int)MathF.Round(targetOrigin.X)}, {(int)MathF.Round(targetOrigin.Y)}, {(int)MathF.Round(targetOrigin.Z)}) | Góc ({rx:F0}°, {ry:F0}°, {rz:F0}°).";
                RefreshStatsLabel();
                _viewportPanel.Invalidate();
                return;
            }

            // Nhánh 2: Chế độ [Hình & Trục] khi có Khối 3D hiển thị
            if (HasVisibleMeshes())
            {
                var targetGroup = GetMeshGroup(_selectedMesh ?? ActiveMesh);
                if (targetGroup.Count > 0 && ComputeMeshesBounds(targetGroup, out Vector3 gMin, out Vector3 gMax))
                {
                    Vector3 currCenter = (gMin + gMax) * 0.5f;
                    Vector3 delta = targetOrigin - currCenter;

                    if (shouldPushUndo) PushUndoState();
                    _hasManualAxisOverride = false;

                    bool nonZeroAngle = MathF.Abs(rx) > 0.1f || MathF.Abs(ry) > 0.1f || MathF.Abs(rz) > 0.1f;
                    foreach (var m in targetGroup)
                    {
                        if (delta.LengthSquared() > 1e-4f)
                            m.Translate(delta);
                        m.SetLocalRotationAroundPivot(targetRot, targetOrigin);
                        if (nonZeroAngle) m.HasUserRotated = true;
                    }

                    SyncCameraPivotToActiveShape();
                    _lblStatusText.Text = $"Đã chuyển Khối 3D & Trục tới O({(int)MathF.Round(targetOrigin.X)}, {(int)MathF.Round(targetOrigin.Y)}, {(int)MathF.Round(targetOrigin.Z)}) | Góc ({rx:F0}°, {ry:F0}°, {rz:F0}°).";
                    RefreshStatsLabel();
                    _viewportPanel.Invalidate();
                    return;
                }
            }

            // Nhánh 3: Chế độ [Hình & Trục] khi chỉ có nét phác thảo 2D
            if (_sketchLayer.HasStrokes)
            {
                var st = _sketchLayer.SelectedStroke ?? _sketchLayer.Strokes[_sketchLayer.Strokes.Count - 1];
                if (st.Points.Count >= 2)
                {
                    float minX = float.MaxValue, minY = float.MaxValue;
                    float maxX = float.MinValue, maxY = float.MinValue;
                    foreach (var p in st.Points)
                    {
                        if (p.X < minX) minX = p.X;
                        if (p.Y < minY) minY = p.Y;
                        if (p.X > maxX) maxX = p.X;
                        if (p.Y > maxY) maxY = p.Y;
                    }
                    PointF oldCenter = new PointF((minX + maxX) * 0.5f, (minY + maxY) * 0.5f);
                    Vector3 newScreen = _camera.ProjectToScreen(targetOrigin, _viewportPanel.ClientSize);
                    float dx = newScreen.X - oldCenter.X;
                    float dy = newScreen.Y - oldCenter.Y;

                    if (shouldPushUndo) PushUndoState();
                    for (int i = 0; i < st.Points.Count; i++)
                        st.Points[i] = new PointF(st.Points[i].X + dx, st.Points[i].Y + dy);

                    bool nonZeroAngle = MathF.Abs(rx) > 0.1f || MathF.Abs(ry) > 0.1f || MathF.Abs(rz) > 0.1f;
                    if (nonZeroAngle)
                    {
                        _hasManualAxisOverride = true;
                        _manualAxisOriginWorld = targetOrigin;
                        _manualAxisRotation = targetRot;
                    }
                    else
                    {
                        _hasManualAxisOverride = false;
                    }

                    SyncCameraPivotToActiveShape();
                    _lblStatusText.Text = $"Đã dời nét phác thảo 2D & Trục tới O({(int)MathF.Round(targetOrigin.X)}, {(int)MathF.Round(targetOrigin.Y)}, {(int)MathF.Round(targetOrigin.Z)}).";
                    RefreshStatsLabel();
                    _viewportPanel.Invalidate();
                }
            }
        }

        private void RefreshStatsLabel()
        {
            int totalVerts = _sceneMeshes.Sum(m => m.Vertices.Count);
            int totalFaces = _sceneMeshes.Sum(m => m.Triangles.Count);
            string timePart = _lastAlgoExecutionMs > 0.01 ? $" | {_lastAlgoExecutionMs:F0}ms" : "";
            _lblMeshStats.Text = $"2D:{_sketchLayer.Strokes.Count} | Khối:{_sceneMeshes.Count} | Mặt:{totalFaces} ({totalVerts}đ){timePart} [B]";
        }

        private StudioHistoryState CaptureHistoryState()
        {
            var meshes = new List<TeddyMesh>(_sceneMeshes.Count);
            foreach (var m in _sceneMeshes) meshes.Add(m.Clone());
            return new StudioHistoryState
            {
                Meshes = meshes,
                SketchStrokes = _sketchLayer.CloneStrokes(),
                HasManualAxisOverride = _hasManualAxisOverride,
                ManualAxisOriginWorld = _manualAxisOriginWorld,
                ManualAxisRotation = _manualAxisRotation
            };
        }

        private void ApplyHistoryState(StudioHistoryState state)
        {
            _sceneMeshes.Clear();
            foreach (var m in state.Meshes) _sceneMeshes.Add(m.Clone());
            _sketchLayer.RestoreStrokes(state.SketchStrokes);
            _hasManualAxisOverride = state.HasManualAxisOverride;
            _manualAxisOriginWorld = state.ManualAxisOriginWorld;
            _manualAxisRotation = state.ManualAxisRotation;
            _selectedMesh = null;
            _selectedSurfaceLine = null;
            UpdateDeleteButtonState();
            RefreshStatsLabel();
            SyncManualCoordInputsFromScene(force: true);
        }

        private void PushUndoState()
        {
            _undoStack.Push(CaptureHistoryState());
            _redoStack.Clear();
        }

        private void RestoreFromUndoWithoutRedo()
        {
            if (_undoStack.Count == 0) return;
            ApplyHistoryState(_undoStack.Pop());
        }

        private void PerformUndo()
        {
            if (_undoStack.Count == 0) return;
            _redoStack.Push(CaptureHistoryState());
            ApplyHistoryState(_undoStack.Pop());
            SyncCameraPivotToActiveShape();
            UpdateStatus("Đã hoàn tác thao tác trước đó.");
            _viewportPanel.Invalidate();
        }

        private void PerformRedo()
        {
            if (_redoStack.Count == 0) return;
            _undoStack.Push(CaptureHistoryState());
            ApplyHistoryState(_redoStack.Pop());
            SyncCameraPivotToActiveShape();
            UpdateStatus("Đã làm lại thao tác vừa hoàn tác.");
            _viewportPanel.Invalidate();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.F1)
            {
                ToggleMove3DMode();
                return true;
            }
            if (keyData == (Keys.Control | Keys.Z))
            {
                PerformUndo();
                return true;
            }
            if (keyData == (Keys.Control | Keys.Y))
            {
                PerformRedo();
                return true;
            }

            // Khi con trỏ đang đặt trong ô nhập số tọa độ (NumericUpDown): nhường toàn bộ phím số, dấu âm, Backspace, Delete cho ô nhập!
            if (_manualCoordPanel != null && _manualCoordPanel.Visible && _manualCoordPanel.ContainsFocus)
            {
                return base.ProcessCmdKey(ref msg, keyData);
            }

            if (keyData == Keys.T)
            {
                ToggleManualCoordPanel(focusFirstBox: _manualCoordPanel == null || !_manualCoordPanel.Visible);
                return true;
            }
            if (keyData == Keys.Delete || keyData == Keys.Back)
            {
                if (_sketchLayer.SelectedStroke != null || _selectedSurfaceLine != null || _selectedMesh != null)
                {
                    DeleteSelectedEntity();
                    return true;
                }
            }
            if (keyData == Keys.D || keyData == (Keys.Shift | Keys.D))
            {
                ApplyConvert3DTo2D();
                return true;
            }
            if (keyData == Keys.F)
            {
                ApplyFillRegionFromSketch();
                return true;
            }
            if (keyData == Keys.A)
            {
                Toggle3DAxes();
                return true;
            }
            if (keyData == Keys.B)
            {
                ToggleBenchmarkOverlay();
                return true;
            }
            if (keyData == Keys.Space)
            {
                ResetActiveRotationAndCamera();
                return true;
            }
            if (keyData == Keys.Tab)
            {
                if (_floatingRightClickToolbar != null && _floatingRightClickToolbar.Visible)
                    HideFloatingRightClickToolbar();
                else
                    ShowFloatingRightClickToolbar(_isMouseInViewport ? _currentMousePos : new Point(40, 40));
                return true;
            }
            if (keyData == Keys.Escape)
            {
                if (_floatingRightClickToolbar != null && _floatingRightClickToolbar.Visible)
                {
                    HideFloatingRightClickToolbar();
                    return true;
                }
                if (_sketchToolMode == Sketch2DToolMode.EraseStroke || _sketchToolMode == Sketch2DToolMode.Move3DMesh)
                {
                    _sketchToolMode = Sketch2DToolMode.DrawStroke;
                    Update2DToolSelection();
                    UpdateStatus("Đã quay về chế độ Vẽ 2D.");
                    _viewportPanel.Invalidate();
                    return true;
                }
                if (_sketchLayer.SelectedStroke != null || _selectedSurfaceLine != null || _selectedMesh != null)
                {
                    ClearSelection();
                    UpdateStatus("Đã hủy chọn.");
                    return true;
                }
                foreach (var m in _sceneMeshes) m.ActiveBaseRing = null;
                SetAlgorithmStepView(TeddyAlgorithmStepView.Final3DModel);
                UpdateStatus("Đã hủy vòng chọn và quay về chế độ phác thảo 2D.");
                _viewportPanel.Invalidate();
                return true;
            }
            if (keyData >= Keys.D0 && keyData <= Keys.D7)
            {
                int stepIdx = keyData - Keys.D0;
                SetAlgorithmStepView((TeddyAlgorithmStepView)stepIdx);
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        private void UpdateDeleteButtonState()
        {
            if (_btnDeleteSelected != null)
            {
                if (_sketchLayer.SelectedStroke != null)
                {
                    _btnDeleteSelected.Enabled = true;
                    UITheme.StyleButton(_btnDeleteSelected, IconType.Trash, "Xóa 2D", ButtonVariant.Danger, false, _toolTip, "Xóa nét phác thảo 2D đang chọn (Delete)");
                }
                else if (_selectedSurfaceLine != null)
                {
                    _btnDeleteSelected.Enabled = true;
                    UITheme.StyleButton(_btnDeleteSelected, IconType.Trash, "Xóa nét", ButtonVariant.Danger, false, _toolTip, "Xóa nét vẽ 3D đang chọn (Delete)");
                }
                else if (_selectedMesh != null)
                {
                    _btnDeleteSelected.Enabled = true;
                    UITheme.StyleButton(_btnDeleteSelected, IconType.Trash, "Xóa khối", ButtonVariant.Danger, false, _toolTip, "Xóa khối 3D đang chọn (Delete)");
                }
                else
                {
                    _btnDeleteSelected.Enabled = false;
                    UITheme.StyleButton(_btnDeleteSelected, IconType.Trash, "Xóa", ButtonVariant.Default, false, _toolTip, "Click chọn nét 2D, nét 3D hoặc khối 3D để xóa");
                }
                _btnDeleteSelected.Invalidate();
            }
            RefreshStatsLabel();
        }

        private void ClearSelection()
        {
            if (_sketchLayer.SelectedStroke != null || _selectedSurfaceLine != null || _selectedMesh != null)
            {
                _sketchLayer.SelectedStroke = null;
                _selectedSurfaceLine = null;
                _selectedMesh = null;
                UpdateDeleteButtonState();
                _viewportPanel.Invalidate();
            }
        }

        private void DeleteSelectedEntity()
        {
            if (_sketchLayer.SelectedStroke != null)
            {
                PushUndoState();
                _sketchLayer.RemoveSelectedOrLastStroke();
                UpdateDeleteButtonState();
                UpdateStatus("Đã xóa nét phác thảo 2D đang chọn. Bấm Ctrl+Z để hoàn tác.");
                _viewportPanel.Invalidate();
                return;
            }

            if (_selectedSurfaceLine != null)
            {
                PushUndoState();
                foreach (var mesh in _sceneMeshes)
                {
                    if (mesh.SurfaceLines.Remove(_selectedSurfaceLine)) break;
                    if (mesh.ActiveBaseRing == _selectedSurfaceLine) { mesh.ActiveBaseRing = null; break; }
                }
                _selectedSurfaceLine = null;
                UpdateDeleteButtonState();
                UpdateStatus("Đã xóa nét vẽ bề mặt 3D. Bấm Ctrl+Z để hoàn tác.");
                _viewportPanel.Invalidate();
                return;
            }

            if (_selectedMesh != null)
            {
                PushUndoState();
                _sceneMeshes.Remove(_selectedMesh);
                _selectedMesh = null;
                UpdateDeleteButtonState();
                UpdateStatus("Đã xóa khối 3D đang chọn. Bấm Ctrl+Z để hoàn tác.");
                _viewportPanel.Invalidate();
            }
        }

        private void HandleViewportClick(Point clickPt)
        {
            // Ưu tiên 1: Nét phác thảo 2D trong bộ đệm
            var hit2D = _sketchLayer.HitTest(clickPt);
            if (hit2D != null)
            {
                _sketchLayer.SelectedStroke = hit2D;
                _selectedSurfaceLine = null;
                _selectedMesh = null;
                SyncCameraPivotToActiveShape();
                UpdateDeleteButtonState();
                UpdateStatus($"Đã chọn {hit2D.Label} trên lớp 2D. Bấm Delete để xóa hoặc bấm nút chức năng 3D ở trên để áp dụng!");
                _viewportPanel.Invalidate();
                return;
            }

            if (_sceneMeshes.Count == 0)
            {
                ClearSelection();
                return;
            }

            // Ưu tiên 2: Nét vẽ trên bề mặt 3D (Surface Line)
            if (HitTestSurfaceLine(clickPt, _viewportPanel.ClientSize, out var hitLine, out _))
            {
                if (_selectedSurfaceLine == hitLine && HitTestMesh(clickPt, _viewportPanel.ClientSize, out var underMesh))
                {
                    _sketchLayer.SelectedStroke = null;
                    _selectedMesh = underMesh;
                    _selectedSurfaceLine = null;
                    SyncCameraPivotToActiveShape();
                    UpdateDeleteButtonState();
                    UpdateStatus($"Đã chọn Khối 3D ({underMesh!.Vertices.Count} đỉnh). Bấm Delete để xóa hoặc đổi màu khối.");
                    _viewportPanel.Invalidate();
                    return;
                }

                _sketchLayer.SelectedStroke = null;
                _selectedSurfaceLine = hitLine;
                _selectedMesh = null;
                UpdateDeleteButtonState();
                UpdateStatus("Đã chọn nét vẽ 3D trên bề mặt. Bấm Delete để xóa.");
                _viewportPanel.Invalidate();
                return;
            }

            // Ưu tiên 3: Khối 3D
            if (HitTestMesh(clickPt, _viewportPanel.ClientSize, out var hitMesh))
            {
                _sketchLayer.SelectedStroke = null;
                _selectedMesh = hitMesh;
                _selectedSurfaceLine = null;
                SyncCameraPivotToActiveShape();
                UpdateDeleteButtonState();
                UpdateStatus($"Đã chọn Khối 3D ({hitMesh!.Vertices.Count} đỉnh). Bấm Delete để xóa hoặc đổi màu khối.");
                _viewportPanel.Invalidate();
                return;
            }

            ClearSelection();
            UpdateStatus("Đã hủy chọn.");
        }

        private bool HitTestMesh(Point mousePos, Size viewport, out TeddyMesh? hitMesh)
        {
            hitMesh = null;
            if (_sceneMeshes.Count == 0) return false;

            float closestT = float.MaxValue;
            var (rayOrigin, rayDir) = _camera.ScreenPointToRay(mousePos, viewport);
            Vector3 camForward = _camera.GetCameraForwardInWorld();

            foreach (var mesh in _sceneMeshes)
            {
                if (mesh == null || mesh.IsEmpty) continue;
                if (mesh.IsCutOffPiece && _cutPieceVisibility == TeddyCutPieceVisibility.Hidden) continue;

                for (int i = 0; i < mesh.Triangles.Count; i++)
                {
                    var tri = mesh.Triangles[i];
                    if (Vector3.Dot(tri.FaceNormal, camForward) < -0.05f) continue;

                    Vector3 p0 = mesh.Vertices[tri.V0];
                    Vector3 p1 = mesh.Vertices[tri.V1];
                    Vector3 p2 = mesh.Vertices[tri.V2];

                    if (TeddyRaycaster.RayIntersectsTriangle(rayOrigin, rayDir, p0, p1, p2, out float t, out _))
                    {
                        if (t < closestT)
                        {
                            closestT = t;
                            hitMesh = mesh;
                        }
                    }
                }
            }

            return hitMesh != null;
        }

        private bool HitTestSurfaceLine(Point mousePos, Size viewport, out TeddySurfaceLine? hitLine, out TeddyMesh? parentMesh)
        {
            hitLine = null;
            parentMesh = null;
            if (_sceneMeshes.Count == 0) return false;

            float bestDist = float.MaxValue;
            float bestAvgDepth = float.MinValue;

            foreach (var mesh in _sceneMeshes)
            {
                if (mesh == null || mesh.IsEmpty) continue;

                var candidates = new List<TeddySurfaceLine>(mesh.SurfaceLines);
                if (mesh.ActiveBaseRing != null) candidates.Add(mesh.ActiveBaseRing);

                foreach (var line in candidates)
                {
                    if (line.Points.Count == 0) continue;

                    if (line.Points.Count == 1)
                    {
                        Vector3 sp = _camera.ProjectToScreen(line.Points[0], viewport);
                        float d = StrokeProcessor.Distance(mousePos, new PointF(sp.X, sp.Y));
                        float thresh = Math.Max(12f, line.StrokeWidth + 6f);
                        if (d <= thresh)
                        {
                            if (hitLine == null || d < bestDist - 2f || (Math.Abs(d - bestDist) <= 2f && sp.Z > bestAvgDepth))
                            {
                                hitLine = line;
                                parentMesh = mesh;
                                bestDist = d;
                                bestAvgDepth = sp.Z;
                            }
                        }
                        continue;
                    }

                    var screenPts = new List<Vector3>(line.Points.Count);
                    float sumZ = 0f;
                    for (int i = 0; i < line.Points.Count; i++)
                    {
                        Vector3 sp = _camera.ProjectToScreen(line.Points[i], viewport);
                        screenPts.Add(sp);
                        sumZ += sp.Z;
                    }
                    float avgZ = sumZ / line.Points.Count;

                    float minLineDist = float.MaxValue;
                    for (int i = 0; i < screenPts.Count - 1; i++)
                    {
                        float d = DistanceToSegment(
                            mousePos,
                            new PointF(screenPts[i].X, screenPts[i].Y),
                            new PointF(screenPts[i + 1].X, screenPts[i + 1].Y));
                        if (d < minLineDist) minLineDist = d;
                    }

                    if (line.IsClosedRing && screenPts.Count > 2)
                    {
                        float d = DistanceToSegment(
                            mousePos,
                            new PointF(screenPts[screenPts.Count - 1].X, screenPts[screenPts.Count - 1].Y),
                            new PointF(screenPts[0].X, screenPts[0].Y));
                        if (d < minLineDist) minLineDist = d;
                    }

                    float threshold = Math.Max(12f, line.StrokeWidth + 6f);
                    if (minLineDist <= threshold)
                    {
                        if (hitLine == null || minLineDist < bestDist - 2f || (Math.Abs(minLineDist - bestDist) <= 2f && avgZ > bestAvgDepth))
                        {
                            hitLine = line;
                            parentMesh = mesh;
                            bestDist = minLineDist;
                            bestAvgDepth = avgZ;
                        }
                    }
                }
            }

            return hitLine != null;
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

        private void DrawSelectedLineHighlight(Graphics g, Size viewport)
        {
            if (_selectedSurfaceLine == null || _selectedSurfaceLine.Points.Count == 0) return;

            var screenPts = new List<PointF>(_selectedSurfaceLine.Points.Count + 1);
            float minX = float.MaxValue, minY = float.MaxValue;
            float maxX = float.MinValue, maxY = float.MinValue;

            foreach (var pt3D in _selectedSurfaceLine.Points)
            {
                Vector3 sp = _camera.ProjectToScreen(pt3D, viewport);
                screenPts.Add(new PointF(sp.X, sp.Y));
                if (sp.X < minX) minX = sp.X;
                if (sp.Y < minY) minY = sp.Y;
                if (sp.X > maxX) maxX = sp.X;
                if (sp.Y > maxY) maxY = sp.Y;
            }

            if (_selectedSurfaceLine.IsClosedRing && screenPts.Count > 2)
                screenPts.Add(screenPts[0]);

            if (screenPts.Count < 2) return;

            g.SmoothingMode = SmoothingMode.AntiAlias;

            using (Pen glowPen = new Pen(Color.FromArgb(120, 6, 182, 212), _selectedSurfaceLine.StrokeWidth + 6f))
            {
                glowPen.StartCap = LineCap.Round;
                glowPen.EndCap = LineCap.Round;
                glowPen.LineJoin = LineJoin.Round;
                g.DrawLines(glowPen, screenPts.ToArray());
            }

            float pad = 8f;
            RectangleF bbox = RectangleF.FromLTRB(minX - pad, minY - pad, maxX + pad, maxY + pad);
            using (Pen boxPen = new Pen(Color.FromArgb(6, 182, 212), 1.5f))
            {
                boxPen.DashStyle = DashStyle.Dash;
                boxPen.DashPattern = new float[] { 4f, 3f };
                g.DrawRectangle(boxPen, bbox.X, bbox.Y, bbox.Width, bbox.Height);
            }
        }

        private void DrawSelectedMesh3DBoundingBox(Graphics g, Size viewport, TeddyMesh mesh)
        {
            if (mesh == null || mesh.IsEmpty || mesh.Vertices.Count == 0) return;

            if (!ComputeMeshesBounds(new[] { mesh }, out Vector3 min, out Vector3 max)) return;
            float minX = min.X, minY = min.Y, minZ = min.Z;
            float maxX = max.X, maxY = max.Y, maxZ = max.Z;

            Vector3[] corners3D = new Vector3[8]
            {
                new Vector3(minX, minY, minZ),
                new Vector3(maxX, minY, minZ),
                new Vector3(maxX, maxY, minZ),
                new Vector3(minX, maxY, minZ),
                new Vector3(minX, minY, maxZ),
                new Vector3(maxX, minY, maxZ),
                new Vector3(maxX, maxY, maxZ),
                new Vector3(minX, maxY, maxZ)
            };

            PointF[] screenCorners = new PointF[8];
            for (int i = 0; i < 8; i++)
            {
                Vector3 sp = _camera.ProjectToScreen(corners3D[i], viewport);
                screenCorners[i] = new PointF(sp.X, sp.Y);
            }

            int[][] edges = new int[][]
            {
                new int[] {0, 1}, new int[] {1, 2}, new int[] {2, 3}, new int[] {3, 0},
                new int[] {4, 5}, new int[] {5, 6}, new int[] {6, 7}, new int[] {7, 4},
                new int[] {0, 4}, new int[] {1, 5}, new int[] {2, 6}, new int[] {3, 7}
            };

            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (Pen boxPen = new Pen(Color.FromArgb(6, 182, 212), 1.6f))
            {
                boxPen.DashStyle = DashStyle.Dash;
                boxPen.DashPattern = new float[] { 4f, 3f };
                foreach (var edge in edges)
                {
                    g.DrawLine(boxPen, screenCorners[edge[0]], screenCorners[edge[1]]);
                }
            }
        }

        private float GetMeshAverageViewZ(TeddyMesh mesh)
        {
            if (mesh == null || mesh.Vertices.Count == 0) return 0f;
            float sumZ = 0f;
            foreach (var v in mesh.Vertices)
            {
                sumZ += _camera.WorldToView(v).Z;
            }
            return sumZ / mesh.Vertices.Count;
        }

        private void BtnImportObj_Click(object? sender, EventArgs e)
        {
            using var ofd = new OpenFileDialog
            {
                Title = "Mở Mô Hình 3D Wavefront (.OBJ)",
                Filter = "Wavefront OBJ (*.obj)|*.obj|All Files (*.*)|*.*"
            };

            if (ofd.ShowDialog(this) == DialogResult.OK)
            {
                try
                {
                    PushUndoState();
                    _sceneMeshes.Clear();
                    var loaded = ObjExporter.LoadFromFile(ofd.FileName);
                    _sceneMeshes.Add(loaded);
                    _selectedMesh = loaded;
                    _selectedSurfaceLine = null;
                    _camera.Reset();
                    SetAlgorithmStepView(TeddyAlgorithmStepView.Final3DModel);
                    UpdateDeleteButtonState();
                    UpdateStatus($"Đã nạp file .OBJ thành công: {System.IO.Path.GetFileName(ofd.FileName)}");
                    _viewportPanel.Invalidate();
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"Lỗi khi đọc file .OBJ:\n{ex.Message}", "Lỗi", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        private void BtnExportObj_Click(object? sender, EventArgs e)
        {
            if (_sceneMeshes.Count == 0 || _sceneMeshes.All(m => m.IsEmpty))
            {
                MessageBox.Show("Chưa có mô hình 3D nào để xuất! Hãy phác thảo 2D rồi bấm [Tạo Khối 3D] hoặc chọn Khối Cầu/Hộp.",
                    "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            using var sfd = new SaveFileDialog
            {
                Title = "Lưu Mô Hình 3D Ra File .OBJ",
                Filter = "Wavefront OBJ (*.obj)|*.obj",
                FileName = "teddy_model.obj"
            };

            if (sfd.ShowDialog(this) == DialogResult.OK)
            {
                try
                {
                    ObjExporter.SaveToFile(_sceneMeshes, sfd.FileName);
                    string mtlName = System.IO.Path.GetFileName(System.IO.Path.ChangeExtension(sfd.FileName, ".mtl"));
                    UpdateStatus($"Đã xuất đa màu .OBJ + .MTL ({_sceneMeshes.Count(m => !m.IsEmpty)} vật thể): {System.IO.Path.GetFileName(sfd.FileName)} & {mtlName}");
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"Lỗi khi lưu file .OBJ:\n{ex.Message}", "Lỗi", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        private void BtnExportPng_Click(object? sender, EventArgs e)
        {
            if (_sceneMeshes.Count == 0 || _sceneMeshes.All(m => m.IsEmpty))
            {
                MessageBox.Show("Chưa có mô hình 3D nào để xuất ảnh PNG!", "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            using var sfd = new SaveFileDialog
            {
                Title = "Xuất Ảnh Mô Hình 3D (.PNG Nền Trong Suốt)",
                Filter = "PNG Image (*.png)|*.png",
                FileName = "teddy_3d_render.png"
            };

            if (sfd.ShowDialog(this) == DialogResult.OK)
            {
                try
                {
                    using Bitmap snapshot = TeddyRenderer.RenderTransparentSnapshot(
                        Math.Max(1, _viewportPanel.ClientSize.Width),
                        Math.Max(1, _viewportPanel.ClientSize.Height),
                        _sceneMeshes,
                        _camera,
                        _renderStyle,
                        _cutPieceVisibility,
                        _cutSurfaceViewMode,
                        _cutFillColor);
                    snapshot.Save(sfd.FileName, ImageFormat.Png);
                    UpdateStatus($"Đã xuất ảnh PNG nền trong suốt thành công: {sfd.FileName}");
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"Lỗi khi xuất ảnh PNG:\n{ex.Message}", "Lỗi", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }
    }
}
