# Hướng Dẫn Sử Dụng Chi Tiết — Teddy 3D Studio (PaintLike 3D)

Tài liệu này tổng hợp đầy đủ cách sử dụng từng nút chức năng, thao tác chuột và phím tắt trong **Teddy 3D Freeform Modeler** theo quy trình **2 giai đoạn tường minh**:
1. **Giai đoạn 1 (Phác thảo 2D):** Triển khai hình mẫu hoặc kéo **Chuột Trái** vẽ nét nháp 2D lên vùng làm việc (chưa tự động biến thành 3D).
2. **Giai đoạn 2 (Thực thi 3D):** **Click Chuột Phải** mở bảng công cụ nổi và bấm nút thuật toán tương ứng để tạo hoặc biến đổi khối 3D.

---

## 1. Bảng Điều Khiển Chuột & Không Gian 3D

| Thao tác chuột | Chức năng thực hiện | Ghi chú / Mẹo nhanh |
|---|---|---|
| **Kéo Chuột Trái** *(chế độ Vẽ 2D)* | Vẽ nét phác thảo 2D mới vào lớp bộ đệm 2D | Tự động cảnh báo nét đứt đỏ nếu nét vẽ tự cắt nhau |
| **Click Chuột Trái tại chỗ** | Chọn riêng 1 nét 2D, nét vẽ bề mặt 3D hoặc 1 khối 3D | Click vào vùng trống hoặc nhấn `Esc` để hủy chọn |
| **Click Chuột Phải tại chỗ** (`<= 4 px`) | Mở **Thanh Công Cụ Nổi Chuột Phải** ngay tại con trỏ | Hoặc nhấn phím `Tab` để bật/tắt nhanh |
| **Giữ & Kéo Chuột Phải** (`> 4 px`) | **Xoay 3D độc lập** khối đang chọn quanh tâm `O` riêng của nó | Các khối 3D khác đứng yên; hoặc dùng `Alt + Kéo Chuột Trái` |
| **Con Lăn Chuột (Scroll Wheel)** | Thu phóng không gian nhìn (`Zoom` từ `0.35x` đến `4.0x`) | Giữ tỉ lệ chiếu trực giao khớp 1:1 với nét 2D |
| **Giữ & Kéo Chuột Giữa** | Trượt ngang/dọc khung nhìn Camera (`Pan`) | Không làm thay đổi tọa độ thế giới của vật thể |
| **Kéo Tâm `O` / Mũi tên `+X, +Y, +Z`** | Dời tự do khối 3D (kéo `O`) hoặc trượt dọc đúng trục `X / Y / Z` | Giữ `Shift` khi kéo để dời đồng loạt tất cả các khối |
| **Nhấp đúp Chuột Trái vào Tâm `O`** | Mở & đặt con trỏ vào ngay ô **Nhập thủ công tọa độ `X, Y, Z`** | Hoặc nhấn phím `T` |
| **Click La bàn `HỆ TRỤC 3D OXYZ`** *(góc phải)* | Xoay nhanh hình về góc chính diện `+X, -X, +Y, -Y, +Z, -Z` hoặc `Góc 3D (ISO)` | Tác động độc lập lên khối đang chọn |

---

## 2. Thanh Công Cụ Ribbon Trên Cùng (4 Nhóm Cố Định)

### 2.1. Nhóm 1 — Khởi Tạo, Hình Cơ Bản & Phác Thảo 2D

| Nút chức năng | Phím tắt | Cách sử dụng & Kết quả |
|---|---|---|
| **`Init Mới`** | — | Xóa sạch toàn bộ nét 2D và khối 3D để bắt đầu phiên vẽ mới (có thể `Ctrl + Z` để khôi phục). |
| **`Khối Cầu`** | — | Triển khai Hình Tròn 2D → bấm `[Tạo Khối 3D]` sẽ dựng thành **Khối Cầu 3D** chuẩn tròn. |
| **`Khối Hộp`** | — | Triển khai Hình Vuông 2D → bấm `[Tạo Khối 3D]` sẽ dựng thành **Khối Hộp Lập Phương 3D** (`12` cạnh chính). |
| **`Tam Giác`** | — | Triển khai Tam Giác 2D → bấm `[Tạo Khối 3D]` sẽ dựng thành **Khối Chóp Đều 3D** (`8` cạnh gờ chính). |
| **`Ngôi Sao`** | — | Triển khai Ngôi Sao 5 cánh 2D → bấm `[Tạo Khối 3D]` sẽ dựng thành **Khối Ngôi Sao 3D vát 20 mặt kim cương**. |
| **`Hình Thang`** | — | Triển khai Hình Thang Cân 2D → bấm `[Tạo Khối 3D]` sẽ dựng thành **Khối Chóp Cụt / Hình Thang 3D** (`12` cạnh). |
| **`Vẽ 2D`** | `F1` *(đổi Vẽ/Dời)* | Chuyển sang bút vẽ phác thảo 2D bằng Chuột Trái. |
| **`Tẩy 2D`** | — | Kéo Chuột Trái quét qua các nét nháp 2D để tẩy xóa từng nét. |
| **`Hoàn tác` / `Làm lại`** | `Ctrl + Z` / `Ctrl + Y` | Hoàn tác / Làm lại mọi thao tác vẽ 2D, dựng/biến đổi 3D và đặt trục thủ công. |
| **`Khép kín`** | — | Nối mượt điểm cuối về điểm đầu của nét 2D đang chọn để tạo vùng kín hợp lệ trước khi dựng 3D. |
| **`Xóa nháp`** | — | Xóa nhanh toàn bộ các nét nháp 2D đang nằm trong bộ đệm. |
| **`Xóa`** | `Delete` / `Backspace` | Xóa đối tượng đang được chọn (nét 2D, nét vẽ trên bề mặt 3D, hoặc khối 3D). |

### 2.2. Nhóm 2 — Camera Trackball & Chế Độ Hiển Thị (Render)

| Nút chức năng | Phím tắt | Cách sử dụng & Kết quả |
|---|---|---|
| **`Pen & Ink`** | — | Hiển thị tô màu khối phong cách hoạt họa kèm viền mực đen/navy Silhouette (chuẩn bài báo SIGGRAPH '99). |
| **`Tô bóng 3D`** | — | Hiển thị tô bóng khối mượt Studio (Blinn-Phong + Rim Light). |
| **`Lưới + Spine`** | — | Khung trong suốt gồm **Lưới tam giác + Nét trục chính + Trục Xương Sống (Spine)**, tự động **đổi màu phần bị che khuất** (lưới trước Xanh Dương / lưới sau Cam Đỏ; Spine trước Vàng Cam liền / Spine khuất Tím nét đứt). |
| **`Góc gốc`** | `Space` | Đưa hướng xoay của khối đang chọn và Camera về góc nhìn chính diện mặc định. |
| **`Trục 3D`** | `A` | Ẩn / Hiện hệ trục tọa độ `Oxyz` gắn trên từng hình và thẻ La bàn 3D góc phải. |
| **`Màu khối`** | — | Mở bảng màu đổi chất liệu cho khối 3D đang chọn (hoặc toàn bộ khối nếu chưa chọn riêng). |
| **`Màu bút`** | — | Mở bảng màu đổi màu nét vẽ 2D, màu dán nét bề mặt 3D và màu tô vùng 3D. |

### 2.3. Nhóm 3 — Mẫu Đường Cắt 3D & Hiển Thị Mặt Cắt

| Nút chức năng | Cách sử dụng & Kết quả |
|---|---|
| **`Tự Do`, `Thẳng`, `Zíc-zắc`, `Cong`, `Sóng`, `Bậc`, `Chữ V`** | Chọn 1 trong 7 biên dạng cắt → kéo Chuột Trái vẽ đường cắt qua khối 3D → Click Chuột Phải bấm **`[Cắt Khối 3D]`**. |
| **`Màu trong`** | Đổi màu tô riêng cho bề mặt thiết diện phía trong vết cắt (mặc định sẫm màu hơn vỏ ngoài để nổi khối). |
| **`Phần cắt: Hiện / Ẩn`** | Chuyển đổi giữa **Giữ & Hiện** mảnh bị cắt rời bên cạnh hoặc **Ẩn tạm** mảnh rời để nhìn trực diện vào mặt cắt bên trong. |
| **`Đảo bên`** | Đảo chiều phía bị cắt (`Trái ↔ Phải`) cho đường cắt 2D. |

### 2.4. Nhóm 4 — Nhập / Xuất Mô Hình `.OBJ` & Ảnh `.PNG`

| Nút chức năng | Cách sử dụng & Kết quả |
|---|---|
| **`Mở .OBJ`** | Đọc file mô hình 3D chuẩn Wavefront `.OBJ` (tự động nhận diện bảng vật liệu đa màu `.MTL` đi kèm nếu có). |
| **`Lưu .OBJ`** | Xuất toàn bộ các khối 3D hiện có ra cặp file chuẩn `.OBJ + .MTL` giữ nguyên màu sắc từng vùng mặt. |
| **`Xuất Ảnh PNG`** | Xuất hình ảnh kết xuất 3D hiện tại ra file `.PNG` nền trong suốt (`RGBA` 32-bit). |

---

## 3. Thanh Công Cụ Nổi Chuột Phải (Mẫu + Thuật Toán 3D + Di Chuyển)

> **Cách mở:** Click **Chuột Phải tại chỗ** lên vùng vẽ (hoặc nhấn phím **`Tab`**). Bấm **`[Ghim]`** trên thanh tiêu đề nếu muốn giữ cố định trên màn hình (có thể kéo thanh tiêu đề để dời chỗ).

### 3.1. Khu Vực Mẫu Hình 2D
- Gồm 8 mẫu: **`Gấu Teddy`**, **`Quả Cherry`**, **`Con Rắn`**, **`Khối Cầu`**, **`Khối Hộp`**, **`Tam Giác`**, **`Ngôi Sao`**, **`Hình Thang`**.
- Khi bấm sẽ triển khai hình phác thảo 2D ra màn hình (tự động dời ngang gọn gàng nếu đã có hình trước đó) và **giữ bảng công cụ mở** để bạn bấm ngay **`[Tạo Khối 3D]`** bên dưới.

### 3.2. Khu Vực Thuật Toán 3D, Chuyển 2D & Di Chuyển

| Nút chức năng | Phím tắt / Tổ hợp | Đầu vào cần chuẩn bị & Kết quả thực thi |
|---|---|---|
| **`Tạo Khối 3D`** | — | **Đầu vào:** 1 hoặc nhiều nét 2D tự do khép kín (hoặc mẫu 2D).<br>**Kết quả:** Dựng đồng loạt từng hình 2D thành các khối 3D độc lập có tâm xoay riêng. |
| **`3D → 2D [D]`** | `D` *(hoặc `Shift + D`)* | **Đầu vào:** Khối 3D đang chọn (giữ `Shift` hoặc bỏ chọn để áp dụng cho **tất cả** khối 3D).<br>**Kết quả:** Chuyển khối 3D ngược về lại nét phác thảo 2D khép kín đúng vị trí & góc nhìn hiện tại để sửa/tẩy 2D hoặc dựng lại 3D. |
| **`Dán Nét 3D`** | `Shift + Click`: Tạo gờ sắc | **Đầu vào:** Nét 2D vẽ đè lên mặt trước khối 3D.<br>**Kết quả:** Dán nét màu bám sát bề mặt khối 3D. Vẽ nét gạch zíc-zắc qua nét cũ rồi bấm để **xóa nét mặt trước**; giữ **`Shift`** khi bấm để ép lồi/lõm thành **Gờ Sắc 3D (Crease)**. |
| **`Tô Vùng 3D`** | `F` | **Đầu vào:** Vòng Đế Đỏ hoặc 1 nét 2D khoanh kín trên mặt khối.<br>**Kết quả:** Tô các mặt tam giác nằm trong vùng khoanh bằng `Màu bút`. |
| **`Đặt Vòng Đế`** | — | **Đầu vào:** 1 nét 2D khoanh kín trên bề mặt khối 3D.<br>**Kết quả:** Chiếu thành **Vòng Đế Đỏ (`ActiveBaseRing`)** làm chân đế cho bước Đùn/Khoét hoặc Làm mượt Bezier. |
| **`Đùn / Khoét`** | `Shift + Click`: Đùn khối rời | **Đầu vào:** Đã có Vòng Đế Đỏ → xoay nghiêng khối bằng Chuột Phải → vẽ 1 nét vòm 2D xuất phát từ vòng đỏ (vẽ ra ngoài = **Đùn lồi**, vẽ lấn vào trong khối = **Khoét lõm**). *(Mẹo: Có thể vẽ liền 2 nét 2D: Nét 1 khoanh đế + Nét 2 vẽ vòm rồi bấm 1 lần)*. |
| **`Cắt Khối 3D`** | — | **Đầu vào:** 1 đường cắt 2D (nếu chưa vẽ nét sẽ cắt ngang nhanh theo mẫu cắt đang chọn).<br>**Kết quả:** Cắt tách đôi khối hoặc **Cắn khuyết cục bộ (Biting)** nếu nét cắt chỉ ngoạm một phần biên, tự động đóng nắp thiết diện phẳng Steiner-CDT. |
| **`Mượt Bezier`** | — | **Đầu vào:** Vòng Đế Đỏ hoặc 1 nét khoanh 2D qua vùng gồ ghề.<br>**Kết quả:** Xóa lưới nhăn bên trong vòng và đắp lại vòm mượt Cubic Bezier khớp tiếp tuyến mặt ngoài (nếu không khoanh vùng sẽ làm mịn Taubin toàn khối). |
| **`Uốn Khối 3D`** | `Shift + Click`: Xoắn 3D | **Đầu vào:** Vẽ **1 nét cong 2D** (uốn tự động theo trục xương sống *Auto-Spine Bend*) hoặc **2 nét 2D** (Nét 1: trục gốc → Nét 2: dáng uốn mới). Giữ **`Shift`** khi bấm để **Xoắn khối 3D (Twist)** dọc theo nét vẽ. |
| **`Di Chuyển [F1]`** | `F1` | Bật / tắt chế độ **Di chuyển vật thể**: dùng Chuột Trái kéo dời mượt cả **khối 3D** lẫn **hình phác thảo 2D** mà không lo vẽ nhầm nét mới. Nhấn lại `F1` để quay về Vẽ 2D. |
| **`Nhập Tọa Độ [T]`** | `T` | Mở và đặt con trỏ vào bảng **Nhập thủ công trục tọa độ `O(X, Y, Z)` & Góc xoay**. |

### 3.3. Khu Vực Minh Họa Bước Thuật Toán (`0–7`) & Kiểm Định

| Nút / Phím tắt | Nội dung hiển thị trực quan |
|---|---|
| **`0. Khối 3D`** (`Phím 0`) | Quay về mô hình 3D hoàn chỉnh để tiếp tục thao tác. |
| **`1. Đa giác`** (`Phím 1`) | Hình 13a: Đa giác biên 2D sau khi lấy mẫu độ dài cạnh đều nhau. |
| **`2. CDT`** (`Phím 2`) | Hình 13b: Lưới Constrained Delaunay & phân loại tam giác `T` (Terminal), `S` (Sleeve), `J` (Junction). |
| **`3. Trục thô`** (`Phím 3`) | Hình 13c: Trục Chordal Axis thô nối trung điểm các cạnh nội bộ trước khi cắt tỉa. |
| **`4. Spine`** (`Phím 4`) | Hình 13d–f & 14: Vòng tròn kiểm tra cắt tỉa (Oriented Semicircle Pruning) và trục xương sống `Spine` chính thức. |
| **`5. Oval 3D`** (`Phím 5`) | Hình 15a–c: Trục `Spine` nâng độ cao `±Z` và các cung sườn elip 1/4 (`Quarter-Oval Ribs`). |
| **`6. Đùn 17-18`** (`Phím 6`) | Hình 17–19: Vòng đế, nét đùn, thang quét 2 con trỏ `L ↔ R` và các lát cắt khung không xoắn RMF (hiện sau khi Đùn). |
| **`7. Bezier 21`** (`Phím 7`) | Hình 10 & 21: Biên lỗ đã xóa, lưới đáy Steiner-CDT và các cung vòm Cubic Bezier (hiện sau khi Mượt Bezier). |
| **`Tái lưới`** | Tái chia lưới đẳng hướng bảo toàn đa tạp 4 pha (Split / Safe Link-Collapse / Valence-6 Flip / Taubin Fairing). |
| **`Đo [B]`** (`Phím B`) | Bật / tắt thẻ thông số kiểm định đa tạp kín Euler `χ = V - E + F = 2`, góc tam giác nhỏ nhất và thời gian thực thi (ms). |

---

## 4. Bảng Nhập Thủ Công Trục Tọa Độ (`📐 NHẬP THỦ CÔNG TRỤC TỌA ĐỘ`)

| Thành phần | Chức năng & Cách thao tác |
|---|---|
| **`Hình & Trục`** *(Mặc định)* | Nhập số vào **`X`, `Y`, `Z`** (`-5000 .. +5000`) và **`Rx`, `Ry`, `Rz`** (`-360° .. +360°`) rồi nhấn **`Enter`** (hoặc bấm **`[Áp dụng ↵]`** / mũi tên tăng giảm) để dời và xoay chính xác hình đang chọn cùng hệ trục của nó. |
| **`Chỉ Hệ Trục`** | Đặt riêng vị trí gốc **`O(X, Y, Z)`** và góc nghiêng cho **Hệ trục tọa độ 3D** mà không làm xê dịch hình. Sau khi đặt xong, kéo **Chuột Phải** sẽ xoay khối 3D quay quanh đúng tâm trục thủ công này! |
| **`Về (0,0,0)`** | Đưa nhanh toàn bộ tọa độ `(X, Y, Z)` và góc xoay `(Rx°, Ry°, Rz°)` về `0`. |
| **`Bám tâm`** | Hủy trục lệch thủ công, đưa hệ trục `Oxyz` bám trở lại đúng tâm hình đang chọn. |

---

## 5. Bảng Tra Nhanh Phím Tắt

| Phím tắt | Tác dụng |
|---|---|
| **`F1`** | Chuyển đổi nhanh giữa chế độ **Vẽ 2D** và **Di chuyển vật thể (3D & 2D)** |
| **`Click Chuột Phải` / `Tab`** | Mở / Đóng **Thanh Công Cụ Nổi** (Mẫu hình + Thuật toán 3D + Bước giải thuật) |
| **`D`** / **`Shift + D`** | Chuyển khối 3D đang chọn (hoặc `Shift + D` cho tất cả khối) về lại hình vẽ **2D** |
| **`T`** | Bật / Tắt và đặt con trỏ vào bảng **Nhập thủ công trục tọa độ `Oxyz`** |
| **`F`** | **Tô Vùng 3D** bên trong Vòng Đế Đỏ / nét khoanh 2D bằng Màu bút |
| **`A`** | Bật / Tắt hiển thị **Hệ trục tọa độ 3D `Oxyz`** & La bàn góc phải |
| **`B`** | Bật / Tắt thẻ **Đo kiểm định hình học Benchmark & Euler `V - E + F = 2`** |
| **`0` → `7`** | Chuyển nhanh giữa mô hình 3D (`0`) và 7 bước minh họa thuật toán (`1–7`) |
| **`Space`** | Đưa góc xoay của hình đang chọn và góc nhìn Camera về mặc định |
| **`Delete` / `Backspace`** | Xóa đối tượng đang chọn (nét 2D, nét bề mặt 3D, hoặc khối 3D) |
| **`Ctrl + Z` / `Ctrl + Y`** | Hoàn tác (`Undo`) / Làm lại (`Redo`) |
| **`Esc`** | Đóng menu nổi, thoát chế độ Tẩy/Di chuyển về Vẽ 2D, hoặc hủy chọn đối tượng |
