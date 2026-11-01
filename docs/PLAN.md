# Implementation Plan - Google Calendar Two-Way Synchronization (OAuth 2.0 REST API v3)

### Goal
Mengintegrasikan Dynamic Island dengan Google Calendar API v3 secara dua arah (*two-way sync*), sehingga jadwal yang ditambahkan atau diedit di Dynamic Island secara instan terkirim (*cloud push*) ke akun Google Calendar user (bisa dipantau langsung dari HP Android/iOS, tablet, maupun web Google Calendar), serta event dari Google Calendar dapat ditarik (*pull*) secara otomatis menggunakan otorisasi OAuth 2.0 PKCE yang aman dan terenkripsi Windows DPAPI.

---

### Assumptions
1. Pengguna menjalankan aplikasi di Windows 10/11 dengan akses ke API enkripsi `System.Security.Cryptography.ProtectedData` (Windows DPAPI).
2. Autentikasi OAuth 2.0 menggunakan tipe kredensial **"Desktop Application"** di Google Cloud Platform dengan alur Loopback Redirect (`http://127.0.0.1:[port]`) dan **PKCE (RFC 7636)**.
3. Komunikasi jaringan menggunakan `HttpClient` bawaan .NET 8 dan `System.Text.Json` tanpa menambahkan library eksternal yang berat, menjaga aplikasi tetap ringan (<50MB RAM).
4. Opsi sinkronisasi iCal feed URL yang sudah ada tetap dipertahankan sebagai alternatif kalender universal non-Google (iCloud, Outlook, Canvas).

---

### Plan

#### 1. Konfigurasi Model Pengaturan Google Calendar
- **Files**: `src/Models/AppSettings.cs`
- **Change**:
  - Tambahkan properti Google OAuth: `GoogleClientId`, `GoogleClientSecret`, `GoogleRefreshTokenEncrypted`, `GoogleConnectedEmail`, `IsGoogleCalendarEnabled`, `GoogleCalendarSyncIntervalMinutes`.
  - Tambahkan properti target kalender: `GoogleCalendarId` (default: `"primary"`).
- **Verify**: Periksa integritas serialisasi JSON di `SettingsService` dan pastikan nilai default aman tanpa `NullReferenceException`.

#### 2. Implementasi Modul Keamanan: PKCE Helper & Windows DPAPI
- **Files**: `src/Helpers/OAuthPkceHelper.cs`, `src/Helpers/DpapiHelper.cs`
- **Change**:
  - Buat `OAuthPkceHelper`: menghasilkan string acak kriptografis `code_verifier` (128 karakter Base64URL) dan `code_challenge` SHA-256 sesuai standar RFC 7636.
  - Buat `DpapiHelper`: menyediakan method pembungkus enkripsi dan dekripsi `ProtectedData.Protect` & `ProtectedData.Unprotect` dengan `DataProtectionScope.CurrentUser` untuk mengamankan Refresh Token di penyimpanan lokal.
- **Verify**: Uji fungsionalitas helper untuk memastikan token yang dienkripsi dapat didekripsi kembali secara sempurna pada sesi user Windows yang sama.

#### 3. Implementasi Service Autentikasi Google (OAuth 2.0 Loopback & Token Exchange)
- **Files**: `src/Services/IGoogleCalendarAuthService.cs`, `src/Services/GoogleCalendarAuthService.cs`
- **Change**:
  - Implementasikan `HttpListener` lokal pada port dinamis acak (`http://127.0.0.1:[port]/`) untuk menangkap Authorization Code dari browser.
  - Method `InitiateOAuthLoginAsync()`: merakit URL otorisasi Google (`https://accounts.google.com/o/oauth2/v2/auth`) dengan parameter `scope=https://www.googleapis.com/auth/calendar.events`, `access_type=offline`, dan PKCE challenge, lalu meluncurkan browser default sistem.
  - Method `ExchangeCodeForTokensAsync()`: mengirim POST ke `https://oauth2.googleapis.com/token` untuk menukar authorization code menjadi `access_token` dan `refresh_token`.
  - Method `GetValidAccessTokenAsync()`: otomatis memperbarui `access_token` jika sudah kedaluwarsa menggunakan refresh token yang tersimpan di DPAPI.
  - Method `DisconnectAsync()`: menghapus token dari penyimpanan lokal dan memutus sesi.
- **Verify**: Verifikasi alur penangkapan callback HTTP lokal dan penanganan error timeout jika user membatalkan login di browser.

#### 4. Implementasi Google Calendar REST API Service (CRUD Events)
- **Files**: `src/Services/IGoogleCalendarApiService.cs`, `src/Services/GoogleCalendarApiService.cs`
- **Change**:
  - Method `PushEventAsync(ScheduleItem item)`: POST payload JSON ke `https://www.googleapis.com/calendar/v3/calendars/primary/events` untuk membuat event baru, lalu menyimpan Google Event ID ke `ScheduleItem`.
  - Method `UpdateEventAsync(ScheduleItem item)`: PATCH payload JSON ke endpoint event Google saat judul/waktu/status selesai diubah.
  - Method `DeleteEventAsync(string googleEventId)`: DELETE ke endpoint event Google saat jadwal dihapus dari Dynamic Island.
  - Method `FetchEventsAsync(DateTime timeMin, DateTime timeMax)`: GET daftar event untuk sinkronisasi dua arah.
- **Verify**: Verifikasi format serialisasi payload JSON Google Calendar (`start.dateTime`, `end.dateTime`, `summary`, `description`) sesuai spesifikasi Google API v3.

#### 5. Integrasi Dua Arah pada ScheduleService & Mekanisme Anti-Duplikasi
- **Files**: `src/Services/ScheduleService.cs`, `src/Models/ScheduleItem.cs`
- **Change**:
  - Tambahkan properti `GoogleEventId` dan `IsSyncedToGoogle` pada model `ScheduleItem`.
  - Pada method `ScheduleService.AddItem()`: jika integrasi Google aktif, panggil `PushEventAsync` secara *asynchronous background task* (*fire-and-forget* tanpa memblokir UI thread).
  - Pada method `ScheduleService.RemoveItem()`: panggil `DeleteEventAsync` jika event memiliki `GoogleEventId`.
  - Terapkan filter anti-duplikasi saat menarik event dari Google: cocokkan `GoogleEventId` dengan event lokal agar event yang baru di-push tidak muncul ganda.
- **Verify**: Pastikan penambahan event lokal selesai dalam <5 ms dan event ID dari Google tersimpan dengan benar di `schedules.json`.

#### 6. Integrasi Antarmuka Pengaturan (Settings Window UI)
- **Files**: `src/Views/SettingsWindow.xaml`, `src/ViewModels/SettingsViewModel.cs`
- **Change**:
  - Di tab Kalender `SettingsWindow.xaml`, buat section baru: *"Integrasi Google Calendar (Sinkronisasi Dua Arah)"*:
    - Tombol interaktif *"Hubungkan Akun Google"* / *"Putuskan Akun"*.
    - Kartu status akun: menampilkan email akun Google yang sedang terhubung dan indikator status sinkronisasi.
    - Checkbox toggle: *"Otomatis sinkronkan jadwal baru ke Google Calendar"*.
    - Kolom lipat (Expandable): *"Pengaturan Kredensial Khusus (Client ID & Secret)"* bagi pengguna yang ingin memakai project Google Cloud sendiri.
  - Di `SettingsViewModel`: implementasikan `ConnectGoogleCommand` dan `DisconnectGoogleCommand`.
- **Verify**: Uji tampilan tombol, binding status terhubung/terputus, dan transisi animasi UI saat status akun berubah.

#### 7. Penyempurnaan Reaktif pada IslandViewModel & Penanganan Mode Offline
- **Files**: `src/ViewModels/IslandViewModel.cs`, `src/MainWindow.xaml`
- **Change**:
  - Di `IslandViewModel`: perbarui status sinkronisasi pada tampilan Kalender Dynamic Island.
  - Tampilkan indikator visual kecil (ikon awan/Google) pada kartu agenda yang berhasil ter-push ke Google Calendar.
  - Tambahkan antrean sinkronisasi offline (*offline queue*): jika penambahan event dilakukan saat komputer tanpa koneksi internet, tandai status sebagai pending dan lakukan retry otomatis saat koneksi internet kembali.
- **Verify**: Uji penambahan event saat online dan offline; pastikan UI Dynamic Island tetap lancar tanpa hambatan visual atau lag.

---

### Risks & mitigations
1. **Risiko Pemblokiran Port Callback**: Antivirus atau firewall memblokir port HTTP lokal saat login Google.
   - *Mitigasi*: `HttpListener` menggunakan port acak dinamis (`http://127.0.0.1:0/`) dan dipasang timeout 2 menit agar listener otomatis tertutup jika tidak ada aktivitas.
2. **Risiko Keamanan Token di Komputer Multi-User**:
   - *Mitigasi*: Enkripsi token menggunakan Windows DPAPI (`DataProtectionScope.CurrentUser`), sehingga file kredensial tidak dapat didekripsi oleh user/proses lain di komputer.
3. **Risiko Latensi Jaringan Mengganggu Animasi Island**:
   - *Mitigasi*: Semua panggilan HTTP ke Google API berjalan murni di `Task.Run` latar belakang. UI Dynamic Island langsung meng-update jadwal secara instan tanpa menunggu respons Google.
4. **Risiko Event Terduplikasi (Sync Loop)**:
   - *Mitigasi*: Setiap event yang di-push ke Google menyimpan `GoogleEventId` secara lokal sebagai identitas unik (*idempotency key*).

---

### Rollback plan
- Jika terjadi kendala pada integrasi Google Calendar API, user cukup mematikan toggle `IsGoogleCalendarEnabled` di Settings atau menekan tombol *"Putuskan Akun"*.
- Sistem akan otomatis kembali 100% menggunakan mode penyimpanan lokal dan iCal feed satu arah yang sudah stabil.
- Data jadwal lokal di `schedules.json` di-backup otomatis sebelum sinkronisasi pertama dijalankan.
