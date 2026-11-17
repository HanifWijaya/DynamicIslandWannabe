# 🛠️ Dynamic Island - Master Fixing & Optimization Plan

Dokumen ini berisi rencana aksi perbaikan bertahap (step-by-step) untuk menyelesaikan seluruh bug, memory leak, dan masalah optimisasi performa yang ditemukan pada codebase `Dynamic Island`.

Rencana dibagi menjadi **4 Fase**, diurutkan dari **P0 (Urgent Banget)** hingga **P3 (Less Urgent / Polish)**.

---

## 📑 Daftar Isi Prioritas

1. [Fase 0: Urgent Banget (P0 - Stutter, Frame Drop & GDI Leak) - [SELESAI ✅]](#fase-0-urgent-banget-p0---stutter-frame-drop--gdi-leak---selesai-)
2. [Fase 1: Kritis Stabilitas & Memory Leak (P1 - Leaks & Zombie Process) - [SELESAI ✅]](#fase-1-kritis-stabilitas--memory-leak-p1---leaks--zombie-process---selesai-)
3. [Fase 2: Perbaikan Logika Fitur & Visual (P1/P2 - Bug Fungsionalitas) - [SELESAI ✅]](#fase-2-perbaikan-logika-fitur--visual-p1p2---bug-fungsionalitas---selesai-)
4. [Fase 3: Optimasi Background & Resource Hygiene (P2/P3 - Efisiensi I/O & Baterai) - [SELESAI ✅]](#fase-3-optimasi-background--resource-hygiene-p2p3---efisiensi-io--baterai---selesai-)

---

## Fase 0: Urgent Banget (P0 - Stutter, Frame Drop & GDI Leak) - [SELESAI ✅]

> **Tujuan**: Menghilangkan micro-stuttering parah saat cursor mendekati/menjauhi island, mengembalikan 60/120Hz smooth animations, dan mencegah potensi crash kehabisan GDI handles.

### Step 0.1: Aktifkan Kembali Concurrent Garbage Collection [SELESAI ✅]
* **File Target**: [DynamicIsland.csproj](file:///E:/Project/test-dynamicisland/src/DynamicIsland.csproj#L12)
* **Permasalahan**: `<ConcurrentGarbageCollection>false</ConcurrentGarbageCollection>` membuat seluruh GC menjadi Stop-The-World (menyetop thread UI).
* **Langkah Pengerjaan**:
  1. Buka [DynamicIsland.csproj](file:///E:/Project/test-dynamicisland/src/DynamicIsland.csproj).
  2. Ubah baris 12 menjadi `<ConcurrentGarbageCollection>true</ConcurrentGarbageCollection>` (atau hapus tag tersebut agar menggunakan default runtime `.NET 8`).
* **Verifikasi**: Tidak ada thread pause tak terduga saat GC Gen 2 berjalan di latar belakang.

---

### Step 0.2: Cabut Pemanggilan Agresif `TrimWorkingSet()` dari Seluruh Animasi [SELESAI ✅]
* **File Target**:
  - [MainWindow.Animations.cs](file:///E:/Project/test-dynamicisland/src/MainWindow.Animations.cs#L187-L225)
  - [MainWindow.Animations.cs](file:///E:/Project/test-dynamicisland/src/MainWindow.Animations.cs#L822-L873)
  - [MainWindow.Hud.cs](file:///E:/Project/test-dynamicisland/src/MainWindow.Hud.cs#L236)
  - [MemoryHelper.cs](file:///E:/Project/test-dynamicisland/src/Helpers/MemoryHelper.cs#L21-L37)
* **Permasalahan**:
  `MemoryHelper.TrimWorkingSet()` memicu full GC Gen 2, LOH compaction, `GC.WaitForPendingFinalizers()`, dan `EmptyWorkingSet()` secara sinkron di thread UI setiap kali hover-out dan animasi selesai. Ini memicu ribuan page faults dan membekukan UI thread.
* **Langkah Pengerjaan**:
  1. Hapus pemanggilan `MemoryHelper.TrimWorkingSet()` di event completion animasi pada [MainWindow.Animations.cs](file:///E:/Project/test-dynamicisland/src/MainWindow.Animations.cs#L219) dan [MainWindow.Animations.cs](file:///E:/Project/test-dynamicisland/src/MainWindow.Animations.cs#L866).
  2. Hapus pemanggilan di [MainWindow.Hud.cs](file:///E:/Project/test-dynamicisland/src/MainWindow.Hud.cs#L236).
  3. Batasi pemanggilan `TrimWorkingSet()` **hanya** ketika:
     - User mengaktifkan opsi *Low Memory Mode* di Settings.
     - Island berada dalam status Standby Idle lama (> 5 menit tanpa ada interaksi user sama sekali).
* **Verifikasi**: Animasi hover masuk/keluar island dan ekspansi/kolaps berjalan mulus (60–120 FPS) tanpa lonjakan CPU atau disk page-faulting.

---

### Step 0.3: Bungkus Alokasi GDI Handle Desktop Backdrop dengan `try...finally` [SELESAI ✅]
* **File Target**:
  - [LyricsIslandWindow.xaml.cs](file:///E:/Project/test-dynamicisland/src/Views/LyricsIslandWindow.xaml.cs#L800-L841)
  - [MainWindow.Animations.cs](file:///E:/Project/test-dynamicisland/src/MainWindow.Animations.cs#L1525-L1566)
* **Permasalahan**:
  Objek GDI `hdcSrc`, `hdcDest`, dan `hBitmap` dilepas di alur normal tanpa blok `finally`. Jika terjadi exception (misal saat lock screen atau DPI change), GDI handle bocor setiap detik hingga mencapai batas Windows 10.000 handles.
* **Langkah Pengerjaan**:
  1. Refactor method `UpdateDesktopBackdrop()` di `MainWindow.Animations.cs` dan `UpdateBackdrop()` di `LyricsIslandWindow.xaml.cs`.
  2. Strukturkan alokasi dan pelepasan handle menjadi:
     ```csharp
     IntPtr hdcSrc = GetDC(IntPtr.Zero);
     if (hdcSrc == IntPtr.Zero) return;
     try
     {
         IntPtr hdcDest = CreateCompatibleDC(hdcSrc);
         if (hdcDest == IntPtr.Zero) return;
         try
         {
             IntPtr hBitmap = CreateCompatibleBitmap(hdcSrc, targetW, targetH);
             if (hBitmap == IntPtr.Zero) return;
             try
             {
                 IntPtr hOld = SelectObject(hdcDest, hBitmap);
                 try
                 {
                     // StretchBlt & GetDIBits ...
                 }
                 finally
                 {
                     SelectObject(hdcDest, hOld);
                 }
             }
             finally
             {
                 DeleteObject(hBitmap);
             }
         }
         finally
         {
             DeleteDC(hdcDest);
         }
     }
     finally
     {
         ReleaseDC(IntPtr.Zero, hdcSrc);
     }
     ```
* **Verifikasi**: GDI handle count (dapat dipantau via Task Manager -> Details -> GDI Objects) tetap stabil dan konstan pada angka rendah tanpa kenaikan konstan per detik.

---

## Fase 1: Kritis Stabilitas & Memory Leak (P1 - Leaks & Zombie Process) - [SELESAI ✅]

> **Tujuan**: Mencegah proses aplikasi menggantung di latar belakang saat ditutup dan membersihkan seluruh static event listeners agar memori window dapat di-garbage collect.

### Step 1.1: Unsubscribe Static Events & Bersihkan Timer saat Window Closed [SELESAI ✅]
* **File Target**:
  - [MainWindow.xaml.cs](file:///E:/Project/test-dynamicisland/src/MainWindow.xaml.cs#L272-L325)
  - [LyricsIslandWindow.xaml.cs](file:///E:/Project/test-dynamicisland/src/Views/LyricsIslandWindow.xaml.cs#L128-L142)
* **Permasalahan**:
  `SystemEvents.DisplaySettingsChanged` dan `ThemeService.ThemeChanged` adalah static event yang memegang strong reference ke `MainWindow`. Timer-timer lokal juga tidak dihentikan.
* **Langkah Pengerjaan**:
  1. Di `MainWindow_Closed`:
     - Tambahkan `SystemEvents.DisplaySettingsChanged -= SystemEvents_DisplaySettingsChanged;`
     - Tambahkan `ThemeService.ThemeChanged -= ...;`
     - Hentikan seluruh timer: `_collapseTimer.Stop();`, `_visibilityCheckTimer.Stop();`, `_peekTimer.Stop();`, `_fileTrayIdleTimer.Stop();`, `_hudTimer.Stop();`
     - Lepaskan message hook: `hwndSource?.RemoveHook(HwndMessageHook);`
  2. Pastikan `LyricsIslandWindow` juga meng-unsubscribe semua event handler-nya saat di-close.
* **Verifikasi**: Saat window di-close atau di-recreate, instans lama tidak lagi tertahan di memory dump (GC heap profile).

---

### Step 1.2: Hindari Risiko Zombie Background Process pada Exit [SELESAI ✅]
* **File Target**: [MainWindow.xaml.cs](file:///E:/Project/test-dynamicisland/src/MainWindow.xaml.cs#L272-L325)
* **Permasalahan**:
  `App.xaml.cs` menyetel `ShutdownMode = ShutdownMode.OnExplicitShutdown`. Jika `MainWindow` tertutup tanpa tombol tray (misal Alt+F4 atau crash recovery), proses tetap menggantung di Task Manager.
* **Langkah Pengerjaan**:
  1. Di `MainWindow_Closed`, tambahkan pengecekan:
     ```csharp
     Application.Current.Shutdown();
     ```
* **Verifikasi**: Menutup aplikasi dari mode apapun memastikan proses `DynamicIsland.exe` benar-benar hilang dari Task Manager.

---

### Step 1.3: Amankan OLE DataObject pada Drag & Drop File Shelf [SELESAI ✅]
* **File Target**:
  - [MainWindow.DragDrop.cs](file:///E:/Project/test-dynamicisland/src/MainWindow.DragDrop.cs#L96-L128)
  - [FileTrayService.cs](file:///E:/Project/test-dynamicisland/src/Services/FileTrayService.cs#L490-L513)
* **Permasalahan**:
  `IslandBorder_Drop` adalah `async void` yang memanggil `await _dropLock.WaitAsync()`. Objek Windows COM `IDataObject` hanya valid selama pemanggilan sinkron event `Drop`. Begitu thread melepaskan context untuk menunggu lock, pointer COM bisa di-invalidasi oleh OS (`CO_E_RELEASED`).
* **Langkah Pengerjaan**:
  1. Buat kelas helper atau DTO data ekstraksi sinkron: `ExtractedDropData` yang membaca array `files`, `urls`, `text`, dan `byte[]` stream langsung di dalam blok event `Drop` tanpa `await`.
  2. Oper data hasil ekstraksi (bukan objek `IDataObject` COM unmanaged) ke method pemrosesan asinkron `ProcessDropDataAsync`.
* **Verifikasi**: Drag and drop puluhan file, link gambar web dari browser, atau file dari zip langsung terproses tanpa error COM.

---

## Fase 2: Perbaikan Logika Fitur & Visual (P1/P2 - Bug Fungsionalitas) - [SELESAI ✅]

> **Tujuan**: Memperbaiki fitur Download Tracker yang macet di 0%, banner Steam yang tidak muncul, multi-monitor fullscreen detection, dan cuaca first-run.

### Step 2.1: Perbaiki Download Tracker untuk Browser Downloads & Steam Web CDN [SELESAI ✅]
* **File Target**:
  - [DownloadMonitorService.cs](file:///E:/Project/test-dynamicisland/src/Services/DownloadMonitorService.cs)
  - [IslandViewModel.cs](file:///E:/Project/test-dynamicisland/src/ViewModels/IslandViewModel.cs)
* **Permasalahan**:
  1. Browser download (`.crdownload`, `.part`) memiliki `TotalBytes <= 0`, membuat progress bar selalu 0% dan teks `•••`.
  2. `LoadBannerImage` memanggil `.Freeze()` pada `BitmapImage` dengan URL web secara instan di background thread, menyebabkan exception dan banner Steam selalu `null`.
* **Langkah Pengerjaan**:
  1. **Steam Banner**: Gunakan `HttpClient` untuk mengunduh stream banner Steam CDN ke `MemoryStream`, lalu inisialisasi `BitmapImage` dari memory stream dan freeze secara aman, serta simpan ke disk cache AppData.
  2. **Browser Progress**:
     - Untuk download dengan status `IsIndeterminate` (`TotalBytes <= 0`), sediakan animasi pulse/sweep ring atau tampilkan akumulasi byte yang sudah masuk (`45.2 MB` / compact `45M`) pada arc ring dan label kecepatan.
     - Tambahkan sweep indeterminate arc geometry dinamis.
* **Verifikasi**: Unduhan file dari Chrome/Edge menampilkan kecepatan unduh dan indikator progress yang hidup, serta game banner Steam tampil dengan gambar thumbnail resolusi tinggi.

---

### Step 2.2: Perbaiki Deteksi Fullscreen Multi-Monitor [SELESAI ✅]
* **File Target**: [FullscreenDetector.cs](file:///E:/Project/test-dynamicisland/src/Helpers/FullscreenDetector.cs#L97-L108)
* **Permasalahan**:
  `IsForegroundWindowFullscreen` hanya mengecek apakah jendela foreground menutupi monitornya sendiri, tanpa mengecek apakah monitor tersebut adalah monitor tempat Dynamic Island berada. Menjalankan game/video di Monitor 2 membuat Dynamic Island di Monitor 1 ikut bersembunyi.
* **Langkah Pengerjaan**:
  1. Ambil handle monitor tempat Dynamic Island berada:
     ```csharp
     IntPtr ourMonitor = MonitorFromWindow(ourHwnd, MONITOR_DEFAULTTONEAREST);
     ```
  2. Bandingkan dengan monitor jendela foreground:
     ```csharp
     if (ourMonitor != IntPtr.Zero && hMonitor != ourMonitor) return false;
     ```
* **Verifikasi**: Bermain game fullscreen di monitor sekunder tidak menyebabkan Dynamic Island di monitor utama menghilang.

---

### Step 2.3: Perbaiki Geolocation Race Condition pada `WeatherService` [SELESAI ✅]
* **File Target**: [WeatherService.cs](file:///E:/Project/test-dynamicisland/src/Services/WeatherService.cs)
* **Permasalahan**:
  Saat pertama kali dibuka, cuaca langsung mengambil koordinat Jakarta karena task geolocation berjalan asinkron di belakang. Begitu koordinat asli ditemukan, cuaca tidak di-refresh lagi karena kena throttle 10 menit.
* **Langkah Pengerjaan**:
  1. Pisahkan pemanggilan inisialisasi: jalankan geolocation terlebih dahulu (dengan timeout 3-4 detik). Jika berhasil mendapatkan lat/lon, langsung gunakan koordinat tersebut untuk fetch cuaca perdana.
  2. Jika geolocation selesai lebih lambat dari fetch pertama, picu pembaruan ulang `RefreshWeatherAsync(force: true)` dan invoke event `WeatherUpdated`.
* **Verifikasi**: Lokasi cuaca dan temperatur langsung mencerminkan kota tempat user berada sejak detik pertama.

---

## Fase 3: Optimasi Background & Resource Hygiene (P2/P3 - Efisiensi I/O & Baterai) - [SELESAI ✅]

> **Tujuan**: Menghemat penggunaan baterai laptop, mengurangi disk I/O yang tidak perlu, dan membersihkan pemborosan alokasi memori.

### Step 3.1: Hentikan Polling Disk ACF Steam saat Status Idle & Steam Mati [SELESAI ✅]
* **File Target**: [DownloadMonitorService.cs](file:///E:/Project/test-dynamicisland/src/Services/DownloadMonitorService.cs)
* **Permasalahan**:
  Setiap 2 detik saat status idle, seluruh drive dipindai untuk membaca file ACF Steam secara berulang, padahal Steam mungkin sedang tidak berjalan dan sudah ada `FileSystemWatcher`.
* **Langkah Pengerjaan**:
  1. Cek apakah ada proses `steam` yang sedang aktif (`Process.GetProcessesByName("steam").Length > 0`) sebelum melakukan pemindaian ACF.
  2. Naikkan interval idle check dari 2 detik menjadi 10 detik jika tidak ada aktivitas unduhan terdeteksi.
* **Verifikasi**: Disk read activity pada resource monitor Windows berada di 0 B/s saat idle.

---

### Step 3.2: Satukan Timer Backdrop Capture Window Lirik [SELESAI ✅]
* **File Target**:
  - [MainWindow.Animations.cs](file:///E:/Project/test-dynamicisland/src/MainWindow.Animations.cs#L1568-L1571)
  - [LyricsIslandWindow.xaml.cs](file:///E:/Project/test-dynamicisland/src/Views/LyricsIslandWindow.xaml.cs)
* **Permasalahan**: Dobel capture desktop 2x per detik saat window lirik aktif.
* **Langkah Pengerjaan**:
  1. Matikan `_backdropTimer` independen di `LyricsIslandWindow`.
  2. Biarkan pembaruan backdrop lirik di-drive secara terpadu oleh event posisi/size change atau dari timer utama `MainWindow`.
* **Verifikasi**: Beban GPU saat jendela lirik aktif berkurang separuhnya.

---

### Step 3.3: Freeze Dynamic Brushes di ViewModel [SELESAI ✅]
* **File Target**: [IslandViewModel.cs](file:///E:/Project/test-dynamicisland/src/ViewModels/IslandViewModel.cs)
* **Permasalahan**: Instansiasi `new SolidColorBrush(...)` berulang kali di dalam getter property tanpa `.Freeze()`.
* **Langkah Pengerjaan**:
  1. Buat static readonly brush bertipe `SolidColorBrush` yang sudah di-freeze di awal untuk setiap kode warna (#0A84FF, #30D158, #FF9F0A, #66C0F4, dsb).
  2. Kembalikan referensi brush tersebut di property `DownloadProgressStrokeBrush`, `DownloadSourceBadgeBackground`, dan `DownloadSourceBadgeBrush`.
* **Verifikasi**: Tidak ada alokasi brush baru per tick saat download berjalan (zero allocation pada getter).

---

### Step 3.4: Implementasi Lifecycle `IDisposable` pada Core Services & ViewModel [SELESAI ✅]
* **File Target**:
  - [SpotifyMediaService.cs](file:///E:/Project/test-dynamicisland/src/Services/SpotifyMediaService.cs)
  - [ScheduleService.cs](file:///E:/Project/test-dynamicisland/src/Services/ScheduleService.cs)
  - [IslandViewModel.cs](file:///E:/Project/test-dynamicisland/src/ViewModels/IslandViewModel.cs)
  - [MainWindow.xaml.cs](file:///E:/Project/test-dynamicisland/src/MainWindow.xaml.cs)
* **Permasalahan**: Timers background, WinEvent hooks, dan file watchers tidak memiliki method shutdown yang terpadu.
* **Langkah Pengerjaan**:
  1. Implementasikan `IDisposable` pada `SpotifyMediaService` untuk menghentikan `_reconnectTimer` dan `_timelineTimer`.
  2. Implementasikan `IDisposable` pada `ScheduleService` untuk menghentikan `_reminderTimer` dan periodic sync.
  3. Implementasikan `IDisposable` pada `IslandViewModel` untuk mendispose seluruh service anak dan timer saat aplikasi ditutup.
* **Verifikasi**: Semua handle Win32, timer thread, dan hooks terlepas bersih saat aplikasi ditutup.

---

## 🚀 Rekomendasi Alur Eksekusi

1. **Sprint 1 (Immediate)**: Eksekusi **Fase 0** (Step 0.1, Step 0.2, Step 0.3) untuk langsung melenyapkan patah-patah/stuttering dan mengamankan GDI handles.
2. **Sprint 2 (Stability)**: Eksekusi **Fase 1** (Step 1.1, Step 1.2, Step 1.3) untuk menjamin memory lifecycle bersih dan drag-drop aman.
3. **Sprint 3 (Features)**: Eksekusi **Fase 2** (Step 2.1, Step 2.2, Step 2.3) untuk memoles fitur download, multi-monitor, dan cuaca.
4. **Sprint 4 (Efficiency)**: Eksekusi **Fase 3** (Step 3.1 s.d. 3.4) untuk kebersihan resource background & efisiensi baterai.
