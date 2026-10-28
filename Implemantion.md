# IMPLEMENTATION PLAN: FITUR BARU & OPTIMISASI DYNAMIC ISLAND

## 🎯 Target Utama
1. **Optimisasi RAM Ekstrem (< 8-10 MB Idle)**: Mengurangi konsumsi memori dan beban CPU/GPU untuk laptop berspesifikasi rendah (laptop kentang) melalui decode bitmap beresolusi rendah, throttling backdrop dinamis, dan konsolidasi timer.
2. **Custom Side Taskbar / Dock Vertikal (Ala Hyprland Rice - Gambar 2)**: Menghadirkan taskbar vertikal melayang di tepi kiri layar dengan workspace indicator, app launcher, quick status (WiFi, volume, baterai), dan jam vertikal minimalis.
3. **Sticky Top Bezel dengan Mekanisme "Pull-to-Detach" (Tear-off - Gambar 1)**: Menempelkan island ke tepi atas monitor secara default (sticky/bezel dock), dengan kemampuan ditarik lepas ke bawah menggunakan mouse menjadi floating island bebas, serta magnetik snap-back saat didekatkan kembali ke atas.

---

## 📋 Asumsi Teknis
1. Aplikasi tetap berjalan di platform .NET 8.0 WPF pada Windows 10 & 11 (x64) secara native tanpa dependensi runtime berat seperti WebView2/Chromium untuk menjaga efisiensi RAM laptop kentang.
2. Custom Side Taskbar dapat diaktifkan atau dinonaktifkan kapan saja melalui menu Pengaturan (*Settings Window*), sehingga pengguna yang hanya menginginkan Dynamic Island saja tidak terbebani alokasi memori ekstra.
3. Interaksi Sticky dan Pull-to-Detach menggunakan deteksi mouse drag delta dengan ambang batas (threshold) pelepasan elastis ~35 piksel.

---

## 🛠️ Langkah-Langkah Rencana Implementasi

### Step 1: Optimisasi Decode Bitmap Album Art & Manajemen Memori GSMTC
- **Files**: `src/Services/SpotifyMediaService.cs`, `src/Helpers/MemoryHelper.cs`
- **Perubahan**:
  - Konfigurasi `BitmapImage.DecodePixelWidth = 120` dan `BitmapCacheOption.OnLoad` saat mengonversi stream cover art GSMTC agar gambar tidak di-decode pada resolusi asli (640x640 ARGB) yang memboroskan memori hingga 1.6 MB per lagu.
  - Tambahkan pembersihan/disposal stream thumbnail lama secara eksplisit saat lagu berganti.
  - Panggil `MemoryHelper.TrimWorkingSet()` saat lagu berhenti atau aplikasi kembali ke status idle.
- **Verifikasi**: Jalankan `dotnet build src/DynamicIsland.csproj` dan periksa memory working set saat memutar lagu.

### Step 2: Throttling Desktop Backdrop Capture & Konsolidasi Heartbeat Timer
- **Files**: `src/MainWindow.xaml.cs`
- **Perubahan**:
  - Hentikan `_backdropTimer` sepenuhnya saat island berada dalam mode Idle/Collapsed dan saat tema bukan kaca (*Frosted Glass*).
  - Konsolidasikan timer background (`_visibilityCheckTimer`, `_memoryTrimTimer`) ke dalam interval adaptif (lambat saat idle, cepat saat interaktif) guna mengeliminasi lonjakan CPU pada GPU/prosesor hemat daya.
- **Verifikasi**: Pantau penggunaan CPU di Task Manager saat aplikasi idle; harus stabil pada 0.0% CPU dan < 10 MB RAM.

### Step 3: Penambahan Konfigurasi Settings untuk Side Taskbar & Sticky Mode
- **Files**: `src/Models/AppSettings.cs`, `src/ViewModels/SettingsViewModel.cs`, `src/Views/SettingsWindow.xaml`
- **Perubahan**:
  - Tambahkan properti pengaturan:
    - `bool IsSideTaskbarEnabled { get; set; } = false;`
    - `bool IsStickyTopDocked { get; set; } = true;`
    - `bool AutoSnapToTop { get; set; } = true;`
  - Tambahkan kontrol toggle UI di `SettingsWindow.xaml` untuk mengaktifkan/menonaktifkan Custom Side Taskbar dan mode Sticky Top.
- **Verifikasi**: Buka jendela Settings, ubah toggle, lalu pastikan nilai tersimpan dengan benar di `settings.json`.

### Step 4: Implementasi Sticky Top Island & Mekanisme "Pull-to-Detach" (Tear-off)
- **Files**: `src/MainWindow.xaml.cs`, `src/Helpers/WindowHelper.cs`
- **Perubahan**:
  - Buat state `_isDockedToTop` di `MainWindow.xaml.cs`.
  - Pada mode Sticky (`_isDockedToTop = true`), posisikan window tepat di `Top = 0` (menempel rata pada bezel monitor).
  - Pada event `IslandBorder_MouseLeftButtonDown` dan `MouseMove`:
    - Rekam titik awal klik kursor (`_dragStartPoint`).
    - Jika kursor ditarik ke bawah melebihi batas toleransi elastis (delta Y > 35px), lepaskan kuncian (*detach*): ubah `_isDockedToTop = false`, perbarui sudut kelengkungan border (menjadi full capsule rounded pill), dan aktifkan pergerakan bebas window via `DragMove()`.
  - Pada event `MouseLeftButtonUp`:
    - Jika posisi jendela `Top < 40px` dan `AutoSnapToTop` aktif, jalankan animasi pergeseran halus (*spring snap*) kembali ke `Top = 0` dan kunci kembali ke status sticky (`_isDockedToTop = true`).
- **Verifikasi**: Tarik island dari tepi atas ke arah bawah; amati efek pelepasan elastis ke mode floating bebas. Geser kembali mendekati bezel atas; amati magnetik snap-back ke posisi menempel.

### Step 5: Pembuatan UI Custom Side Taskbar / Dock Vertikal (Ala Hyprland Rice)
- **Files**: `src/Views/SideTaskbarWindow.xaml`, `src/Views/SideTaskbarWindow.xaml.cs`, `src/Styles/Icons.xaml`
- **Perubahan**:
  - Buat jendela WPF borderless transparan baru `SideTaskbarWindow`:
    - Posisi: Tepi kiri layar (`Left = 0`), lebar ringkas ~44px, tinggi mengikuti area kerja monitor (`SystemParameters.WorkArea.Height`).
    - Sisi Atas: Ikon Launcher / App Hub dengan titik indikator workspace (1, 2, 3, 4).
    - Sisi Tengah: Ikon aplikasi favorit / taskbar running apps minimalis.
    - Sisi Bawah: Status Wi-Fi, toggle volume audio, indikator baterai/kecerahan, dan jam vertikal digital (`20` di atas `53`).
    - Gunakan rendering vector native (Path geometry) tanpa gambar raster berat agar hemat memori (< 3-5 MB RAM).
    - Terapkan `WindowHelper.SetToolWindow()` agar tidak mengotori taskbar atau Alt+Tab.
- **Verifikasi**: Jalankan aplikasi, amati side dock muncul di sisi kiri layar dengan tampilan rapi dan responsif.

### Step 6: Integrasi Lifecycle & Auto-Hide Side Taskbar
- **Files**: `src/App.xaml.cs`, `src/MainWindow.xaml.cs`
- **Perubahan**:
  - Inisialisasi `SideTaskbarWindow` saat startup jika `IsSideTaskbarEnabled = true`.
  - Sinkronkan perilaku auto-hide: saat pengguna membuka game atau video fullscreen, `SideTaskbarWindow` otomatis bersembunyi bersamaan dengan Dynamic Island.
- **Verifikasi**: Buka YouTube fullscreen (F11); pastikan side taskbar dan island otomatis tersembunyi, lalu muncul kembali saat keluar fullscreen.

### Step 7: Verifikasi Efisiensi Akhir pada Laptop Kentang
- **Files**: `benchmark_result.txt`, `src/App.xaml.cs`
- **Perubahan**:
  - Lakukan pengujian memori menyeluruh (RAM idle, saat lagu berganti, saat membuka dock, dan saat drag island).
  - Pastikan total konsumsi working set tetap berada di bawah 20 MB bahkan ketika kedua window (Island + Side Taskbar) aktif bersamaan.
- **Verifikasi**: Jalankan perintah PowerShell `Get-Process DynamicIsland` dan verifikasi bahwa Private Memory dan Working Set tetap ultra-rendah.

---

## ⚠️ Mitigasi Risiko
| Risiko | Dampak | Mitigasi |
| :--- | :--- | :--- |
| **DPI Scaling Mismatch pada Drag-Detach**: Posisi jendela melompat saat ditarik lepas di monitor scaling 125%/150%. | UX terasa kasar / patah-patah. | Normalisasikan koordinat mouse delta menggunakan `VisualTreeHelper.GetDpi(this)`. |
| **Beban Memori Window Tambahan**: Adanya jendela baru (`SideTaskbarWindow`) dapat menambah alokasi memori WPF. | Konsumsi RAM naik pada laptop kentang. | Gunakan XAML murni tanpa background capture / blur kompleks, dan panggil `MemoryHelper.TrimWorkingSet()` saat dock idle. |
| **Benturan dengan Aplikasi Fullscreen**: Taskbar menutupi tombol game atau browser. | Mengganggu alur kerja. | Integrasikan deteksi `FullscreenDetector.IsForegroundWindowFullscreen()` secara langsung ke Side Taskbar. |

---

## 🔄 Rollback Plan
- Semua perubahan diintegrasikan secara modular.
- Jika ada kendala, fitur Side Taskbar dapat dinonaktifkan langsung melalui flag `IsSideTaskbarEnabled = false` di `AppSettings.cs` tanpa memengaruhi fungsi inti Dynamic Island.
- Logika window dragging memiliki fallback ke `DragMove()` standar jika mode sticky dinonaktifkan.
