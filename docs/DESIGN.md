# DESIGN — Koy arayüz tasarımı (M6)

Tasarım proje sahibi tarafından onaylandı (2026-11-04). Kodlarken bu belge esas alınır.

**Tasarımları görmek için:** [`docs/design/index.html`](design/index.html) dosyasını herhangi bir tarayıcıda aç. Tek dosyadır, internet gerekmez; bütün ekranlar sayfa sayfa görünür, düğmeler tıklanabilir. Ekranların kaynak kodu (renkler, ölçüler) `docs/design/source/*.dc.html` dosyalarında; kaynak değişince `python docs/design/build.py` ile `index.html` yeniden üretilir.

**Not (`support.js`):** `source/*.dc.html` dosyaları, tasarım tuvalinin çalışma zamanı olan `support.js` dosyasına başvurur. Bu dosya depoda yoktur; bu yüzden `source/` altındaki dosyalar tarayıcıda tek başına açılınca çalışmaz. Tasarımı görmek için `index.html` kullanılır: kaynakları kendi içine gömer ve `support.js` gerektirmez.

Galerideki beş sayfa:

| Sayfa | İçerik |
|---|---|
| Kararlar ve notlar | Kararlar, ilkeler, M6 yapılacakları, açık sorular |
| Koy uygulaması (ayarlar) | Sekiz ayar sayfası, ilk açılış, sağ alt menü |
| Dock görünümü | Yüzen dock, tam genişlik biçimi, etkileşimler |
| Pencereli görünüm | Aşağı yapış, çekil, yer ayır, iki ekran |
| Çentik görünümü | Durumlar, göstergeler, açık paneller, kısa bildirimler |

## İlkeler
1. Koy, Windows görev çubuğunun kopyası değildir. Saat, pil ve ağ çentikte durur, dock'ta değil.
2. Dock hiçbir pencerenin içeriğini örtmez. Pencere yaklaşınca yer ayırır, aşağı yapışır ya da çekilir; istenirse hiçbir şey yapmadan havada yüzer (Hep havada).
3. Boştayken işlemci kullanımı sıfırdır. Zamanlayıcılar ve animasyonlar yalnız görünen panelde çalışır.
4. Her animasyon amaçlıdır ve bir durum değişikliğini anlatır; yaylar en çok 600 ms sürer. Kendi kendine oynayan süs animasyonu yoktur (müzik gibi canlı içerik istisnadır).
5. Her davranış ayardan değiştirilebilir. Varsayılanlar akıllı seçilir.
6. Her ekranın kendi çentiği ve dock'u vardır. Tam ekran yalnız kendi ekranındaki Koy'u gizler.

## Görsel dil
- **Zemin (koyu tema):** çentiğin dolgusu `#0A0A0B`. Pencere ve dock zemini `#18181B`; dock'ta bu renk %88–96 opaklıkla kullanılır. Kenarlık `rgba(255,255,255,0.10)`. Açık tema aynı rolleri açık renklerle karşılar (aşağıda "Tema ve token sistemi").
- **Vurgu:** `#3B82F6`. Ayarlardan başka renk seçilebilir.
- **Yazı:** metin `#F4F4F5`, ikincil metin `#A1A1AA`. Yazı tipi Segoe UI Variable.
- **Köşeler:** yüzen dock 18 px, Koy penceresi 12 px, çentiğin alt köşeleri 18 px.

## Tema ve token sistemi
Koy penceresi, sihirbaz ve sağ alt menü renk, ölçü ve hareketi koda gömmez; üç kaynaktan alır (`src/App/Resources`):
- **Renkler:** `Theme.Dark.xaml` ve `Theme.Light.xaml` aynı anahtarları (`KoyBgWindow`, `KoyBgRow`, `KoyTextPrimary`, `KoyDangerText`, `KoyScrim` vb.) farklı değerlerle tanımlar. Anahtarlar `DynamicResource` ile okunur, bu yüzden tema değişince açık pencereler yeniden açılmadan güncellenir. Sabit hex kullanılmaz; çentik ve dock'un kendi koyu yüzeyleri (`KoyMenu*`) tema dışında kalır.
- **Ölçüler:** `Tokens.xaml`: yazı boyları (`KoyFontPageTitle` 20, `KoyFontRowTitle` 13.5, `KoyFontBody` 13, `KoyFontCaption` 12), boşluk (`KoySpace1..6`: 4, 8, 12, 16, 24, 32), köşe (`KoyRadiusWindow` 12, `KoyRadiusRow` 8, `KoyRadiusControl` 6, `KoyRadiusSmall` 4), kontrol yüksekliği 28, ikon 16 ve çizgi kalınlığı 2.
- **İkonlar:** `Icons.xaml` içinde Lucide tabanlı çizgi geometrileri, `KoyIcon` denetimiyle çizilir. Emoji ve bitmap ikon yoktur.
- **Stiller:** `Styles.xaml` (başlıklar, satır, düğmeler: ikincil, `PrimaryButtonStyle`, `DangerButtonStyle`; anahtar, onay kutusu, segment, açılır liste, kaydırma çubuğu).
- **Tema seçimi:** Sistem / Koyu / Açık. "Sistem"de Windows uygulama teması (`AppsUseLightTheme`) izlenir. Vurgu rengi varsayılan `#3B82F6`; kullanıcı rengi ya da Windows vurgusu `ThemeManager` tarafından üstüne yazılır. Malzeme Katı / Buzlu / Cam (onaylı kaynak `CamKoy.dc.html` ve `CamCentik.dc.html`). **Koy penceresi, sağ alt menü ve kurulum sihirbazı** katmansız pencere (`WindowChrome`, çerçeve istemci alanına uzatılır) ve Buzlu / Cam'da Windows 11 sistem akriliğini (gerçek bulanıklık) alır; üstüne pencere tonu %86 / %72 opak, başlık çubuğu ve kenar menüsü içerikle aynı ton (demoda kendi zeminleri yok), satırlar beyaz katman (koyu %5, açık %62), segment kutusu `KoyBgSegment`. Köşe ve kenarlık DWM'den: Keskin küçük yuvarlak, Standart ve Yuvarlak Windows'un standart yuvarlağı; koyu / açık çerçeve temaya uyar. **Çentik ve dock** katmanlı pencere oldukları için bulanıklık alamaz; arkadaki metin okunmasın diye daha opaktır: Buzlu %94, Cam %88 (elle sınama 2026-11-11: demodaki %72 "fazla saydam"). Açık çentik ve kart bu opaklıkta `#0A0A0B` (kart tonları beyaz %6 / %9); kapalı çentik, Peek ve HUD hep opak. Dock tam genişlik aynı seviyeyi izler, kapsül %90'dan daha opak olmaz. "Açık çentik malzemeyi izlesin" kapalıysa açık çentik opak kalır. **Okunabilirlik koruması** (varsayılan açık): duvar kağıdının ortalama rengi 16 px'e küçültülerek bir kez ve duvar kağıdı değişince okunur; ikincil metin 4,5:1 altına inecekse Cam → Buzlu → Katı çıkılır (`ReadabilityGuard`, her yüzey kendi opaklığıyla).
- **Doğrulama:** `tools/Koy.UiSnapshots` sayfaları iki temada PNG'ye çizer; arayüz değişikliğinde öncesi/sonrası buradan bakılır.

## Hareket ilkeleri
`Motion.cs` Koy penceresinin bütün geçişlerini tek yerden yönetir. Şablonlar süre yazmaz; tetikleyiciler `Motion.FadeTo`, `Motion.ScaleTo`, `Motion.KnobOn` ekli özelliklerini değiştirir.
- **Süreler (taban, Normal hızda):** hover katmanı 140 ms; basılınca küçülme (0,97) 110 ms; anahtar yayı 260 ms (`BackEase`, genlik 0,45, 18 DIP); sayfa girişi 170 ms solma + 200 ms ile 8 DIP yukarı kayma; sayfadaki satırlar 30 ms + 22 ms × sıra gecikmesiyle (en çok 12 satır) 200 ms solma ve 6 DIP kayma; kaldırma onay kartı sayfa girişiyle aynı.
- **Eğri:** `CubicEase` EaseOut; yalnız anahtar düğmesi yaylanır. Göz yoran, sürekli ya da dikkat dağıtan animasyon yoktur.
- **Tek çarpan:** hız ayarı (Sakin 1,5×, Normal 1×, Hızlı 0,65×, Kapalı 0) süreleri ölçekler. Çarpan 0 ise değerler anında atanır.
- **Azaltılmış hareket:** Windows "animasyonları azalt" (`SystemParameters.ClientAreaAnimation` kapalı) ve "uyum" ayarı açıksa, ya da pil tasarrufu hareketi azaltıyorsa çarpan 0 olur.
- **Boşta sıfır iş:** animasyon yalnız tetiklenince çalışır, biten animasyon saat bırakmaz (`FillBehavior.Stop`).
- Çentik ve dock yay fiziğini (`Core/Animation/Spring`) kullanır; bu belgedeki süreler yalnız Koy penceresi içindir.

## Dock
- **Yüzen (varsayılan):**
  - 60 px yüksekliğinde, ekranın altından 10 px yukarıda durur.
  - Başlat düğmesi varsayılan olarak Koy simgesini gösterir; Koy › Dock'tan Windows logosuna ya da kendi görseline çevrilir.
  - Düzen soldan sağa: Başlat, uygulamalar, ayırıcı, klasörler, son kullanılanlar yığını, (tepsi düğmesi), ayırıcı, Koy simgesi.
  - **Başlat düğmesi:** sol tık Windows'un Başlat menüsünü açar. Sağ tık Windows'un Win+X menüsünün Koy'daki karşılığını açar (iki dock biçiminde de): koyu `KoyMenu*` yüzeyi, 30 px satırlar, ayırıcıyla beş grup (sistem araçları / Terminal ve Terminal (Yönetici) / Görev Yöneticisi, Ayarlar, Dosya Gezgini, Ara, Çalıştır / "Kapat veya oturumu kapat" alt menüsü: Oturumu kapat, Uyku, Kapat, Yeniden başlat / Masaüstü). Simgesiz; alt menülü satırın sağında `IconChevronRight`. Mobilite Merkezi yalnız pilli makinede görünür. Menü açıkken dock gizlenmez, dışarı tıklayınca ya da Esc ile kapanır.
  - Çalışan uygulamanın altında nokta, aktif uygulamanın altında 16 px'lik çizgi görünür.
  - **Sistem tepsisi:** klasörlerin sağında, Koy simgesinin solunda yukarı ok düğmesi. Tıklanınca düğmenin üstünde koyu bir pencere açılır (başlık "Sistem tepsisi", 36 px kareler, en çok 6 simge genişliğinde sarar, boşsa "Tepsi simgesi yok"). Sol tık uygulamaya iletilir ve pencere çift tık süresi kadar açık kalır. Sağ tık uygulamanın menüsünü açar ve pencere AÇIK kalır (Windows'un taşma penceresi gibi); menüden seçim yapılınca ya da pencere ve menünün dışına tıklanınca kısa bir yay animasyonuyla kapanır. Odak kaybı kapatma sebebi değildir (menü öne gelince odak zaten başka sürece geçer); karar `TrayPopupDismissPolicy`'de, yoklama yalnız pencere açıkken (50 ms) yapılır. Düğme yalnız Windows görev çubuğu gizliyken ve ayar açıkken görünür (Dock sayfası "Sistem tepsisini dock'ta göster"). Renkler dock'un sabit koyu token'larıdır (`KoyMenu*`, `KoyNotch*`), ok `IconChevronUp`.
- **Tam genişlik:**
  - 44 px yüksekliğinde. Saat yoktur; sistem tepsisi düğmesi yüzen dock'taki gibi koşulludur.
  - Solda çalan müzik, ortada uygulamalar, sağda (varsa tepsi düğmesi ve) Koy simgesi durur.
  - Uygulama ikonları sola, ortaya ya da sağa alınabilir (Koy › Dock › İkon hizası, varsayılan orta). Başlat düğmesi ve sağ bölüm yerinde kalır.
  - Aktif uygulama, adıyla birlikte hap biçiminde gösterilir.
- **Pencere yaklaşınca** (Koy › Dock):
  - **Yer ayır (varsayılan):** dock alt kenara oturur ve koyu bir şerit olur. Çalışma alanından 46 px ayrılır. Büyütülmüş pencere tam dock'un üstünde biter, arada boşluk kalmaz.
  - **Aşağı yapış:** normal boy bir pencere dock'a yaklaşınca dock alt kenara iner, 60 px'ten 46 px'e incelir, yalnız üst köşeleri yuvarlak kalır. Pencere uzaklaşınca dock yeniden yüzer.
  - **Çekil** (Ayarlar'da "Pencereden çekil"): yalnız bir pencere dock'a yaklaşınca ya da büyütülünce dock gizlenir ve altta 120×4 px'lik bir tutamak kalır. Fare alt kenara inince dock 150 ms sonra geri gelir; pencere uzaklaşınca da kendiliğinden döner.
  - **Hep gizli:** pencereler ne yaparsa yapsın dock, fare alt kenara gelene kadar hep gizlidir.
  - **Hep havada** (yalnız yüzen kapsülde): pencere yaklaşsa ya da büyütülse bile dock asla alta yapışmaz, gizlenmez, yer ayırmaz; her zaman alttan 10 px boşlukla 60 px yükseklikte yüzer. Yalnız gerçek tam ekranda (ve "Tam ekranda gizle" açıkken) gizlenir. Tam genişlikte seçilemez; tam genişliğe geçilirse Yer ayır'a eşlenir.
  - **Gerçek tam ekran** (oyun, F11 tarayıcı, tam ekran video) her modda gizlidir ve kenardan da ASLA açılmaz. Tam ekran üç işaretin birleşimidir: Windows'un tam ekran bildirimi (`SHQueryUserNotificationState`: meşgul / özel kip D3D / sunum), başlık çubuğunun olmayışı, monitörü tamamen kaplama. Büyütülmüş (IsZoomed) pencere tam ekran sayılmaz; yalnız monitöre tam oturan başlıksız büyütülmüş pencere (F11) sayılır. Karar monitör başınadır.
  - **Alt kenardan açılma:** büyütülmüş pencere dock'u gizlediyse (Yer ayır modunda dock zaten görünür kalır) fare o monitörün alt kenarında ~300 ms kesintisiz durunca dock çıkar; fare tuşu basılıyken (pencere sürükleme, boyutlandırma) çıkmaz. Dock'a yürürken kapanmasın diye açıkken bölge yukarı genişler. Fare izleme yalnız dock gizliyken ve 100 ms aralıkla çalışır. Dock sayfasındaki "Alt kenardan aç" ile kapatılabilir (varsayılan açık); kapalıyken büyütülmüş pencerede dock gizli kalır.
- **Etkileşimler:**
  - Pencere önizlemesi 400 ms bekledikten sonra açılır. Aynı uygulamanın pencereleri gruplanmışsa önizlemeler yan yana gösterilir.
  - Sağ tık menüsü: son kullanılan dosyalar, Yeni pencere, Dock'tan kaldır, Bütün pencereleri kapat, Görev Yöneticisi'nde sonlandır.
  - Okunmamış sayısı kırmızı rozetle gösterilir. Dikkat isteyen pencerenin göstergesi turuncudur.
  - Klasöre tıklanınca son dosyalar ızgara halinde açılır.
  - Sabitli uygulamalar sürüklenerek sıralanır: öbür simgeler yayla kayarak yer açar, bırakınca sıra Koy'un ayarlarına yazılır (`DockPinnedOrder`). İlk açılışta Windows'un sırası (Taskband `Favorites`) tohum olarak okunur; okunamazsa klasör sırası kullanılır. Yeni sabitlenen sona eklenir, kaldırılan listeden düşer. Çalışan sabitlenmemiş uygulamalar sürüklenmez.
  - Son kullanılanlar: ayırıcının sağındaki yığın simgesine tıklanınca Windows'un Son Kullanılanlar klasöründen en çok 10 dosya listelenir (klasör yalnız tıklanınca okunur, izleme yok); dosyaya tıklanınca ilişkili uygulamayla açılır. Dock sayfasından kapatılır.
  - Sürükleme: sürüklenen simge için yer açılır. Bir dosya uygulamanın üstüne bırakılınca o uygulamayla açılır.
  - Büyütme efekti isteğe bağlıdır, varsayılan olarak kapalıdır.

### 0.3 Grafit Ada (önizleme, Koy › Dock › Görünüm › "0.3 görünümü", varsayılan kapalı)
Kaynak: `docs/design/source-03/DockKarolu.dc.html` (D2), `DockTekAda.dc.html` (D1), `DockTamGenislik.dc.html` (tam genişlik). Bayrak kapalıyken yukarıdaki dock ve tam genişlikteki Windows görev çubuğu düzeni aynen kalır; Grafit görünümleri pencerede hiç oluşturulmaz. Bayrak açıkken:
- **Ada:** #131214, yüzen 60 DIP, kenardan 10 DIP; altında 2 DIP düz gölge çizgisi (pencerenin içinde kalır). Yüzen ada dört kenarda Grafit'tir.
- **Yapışık ada ("Yer ayır" varsayılanı ve "Aşağı yapış"ta pencere yaklaşınca):** ada küçülmeden (60 DIP) kenara iner, kenar köşeleri düzleşir; "Yer ayır" çalışma alanından 60 DIP ayırır, büyütülmüş pencere tam adanın üstünde biter, arada boşluk kalmaz (bugünkü kapsül 46 DIP'e incelir). Karolar ve simgeler yapışınca ölçü değiştirmez.
- **Grup karoları (Koy › Dock › Görünüm, varsayılan açık = D2):** her grup (Başlat, uygulamalar, klasörler, sağ bölüm) kabarık #1C1B1E karoda: üstte 1 px ışık, altta 2 px gölge çizgisi; karo üstündeki düğmeler #2A2729. Kapalıyken (D1) simgeler doğrudan adada, gruplar oyuk çizgiyle ayrılır.
- **Hover:** simge ekranın ortasına doğru 5 DIP yükselir (kritik sönümlü yay, ~260 ms, geri sekme yok) ve üstünde kabarık etiket çıkar (60 ms gecikme, 120 ms solma, 4 DIP aşağıdan kayma; ayrı Popup). Hover büyütmesi ayarı açıksa büyütme de yükselmeyle birlikte çalışır.
- **Açılış:** kapalı uygulamaya tıklanınca tek zıplama (540 ms, tepe 14 DIP sürenin %42'sinde; tasarımın cubic-bezier anahtar kareleri). Çalışan uygulamanın 5 DIP noktası etkin olunca 16 DIP çizgiye uzar (~380 ms). Hareket azaltmada zıplama yok, geçişler anında.
- **Tam genişlik (yatay kenar):** 44 DIP şerit (bugünkü 48). Solda Başlat ve müzik (kapak rengi sızar; tıklayınca çentikte açılır), ortada uygulamalar (hiza ayarı geçerli; etkin uygulama adıyla kabarık hap, ad en çok 110 DIP), sağda yalnız tepsi oku ve Koy. Saat, pil, ağ, hava ve bildirim çentiktedir: Windows görev çubuğu düzenindeki sistem alanı Grafit'te kurulmaz. Dikey kenarda tam genişlik Grafit'e geçmez (tasarımı yok), bugünkü çubuk kalır.
- **Hareket:** bütün yaylar kritik sönümlü, animasyonda en çok 60 kare/sn (yazılımla çizimde maliyet kare sayısıyla orantılı), hareket bitince kare döngüsü çözülür (AGENTS #6).
- Windows 10'da ışık, gölge çizgisi ve kapak sızıntısı yok (düz renk). DropShadowEffect / BlurEffect yok.
- **Henüz yok:** tam genişlikte taşma için `+N` açılır kutusu (şerit bugünkü küçülme / kırpmayla sığar); dikey adada gösterge yine altta; etiketin konumu 125 / 150 % ölçekte denenmedi.

## Çentik
- **Boşta:** 236×34 px. Solda saat, sağda pil görünür. Bir zamanlayıcı (Pomodoro, sayaç, kronometre) çalışırken pil ve Wi-Fi / Bluetooth simgelerinin yerine kalan süre ("18:24", Odak rengiyle) yazılır; saniyede bir güncellenir, animasyonu yoktur.
- **Boşta, halka modu (Ayarlar › Çentik › Boştayken › Halka ve gün; onaylı kaynak: `CamDurumlar.dc.html`):** solda 18 px pil halkası (kalınlık 2,5, iz beyaz %28, dolu kısım `#4ADE80`, ≤%20 ve şarjda değilken `#FB7185`) ve yanında yüzde, şarjda küçük şimşek; sağda kısa gün ve saat ("Sal 19:21"). Peek'te (300×38) saatin yanına soluk "· 17 Kas" ve Wi-Fi / Bluetooth simgeleri gelir; kapalıyken simge yoktur. Pilsiz kasada yalnız gün ve saat ortada; zamanlayıcı çalışırken süre halkanın yerine yazılır.
- **Müzik çalarken:** solda albüm kapağı, sağda hareketsiz bir dalga simgesi.
- **Göstergeler:** ses ya da parlaklık değişince çentik 260×40 px olur ve gösterge 1,5 sn görünür. Ses göstergesi beyaz, parlaklık göstergesi sarı (`#FACC15`).
- **Biçim (Ayarlar › Çentik):** Ekrana yapışık (varsayılan): kulaklı, ekran kenarına bitişik. Yüzen ada (onaylı kaynak: `CamDurumlar.dc.html`): kulaksız kapsül, üstten 9 px boşluk; köşe yarıçapı kapalı hâllerde yükseklik/2, açık çentikte 30, kartta 26. Tuval aynı kalır, yalnız pencere Top'u kayar. Her durumda (kapalı, Peek, açık, gösterge, kart) aynı şekil.
- **Üst kenar çizgisi (Ayarlar › Çentik › Davranış, proje sahibi isteği 2026-11-15):** çentiğin iki yanından ekranın bütün genişliği boyunca ince çizgi; çentik bu çizginin içinden açılır, gizlenince içine çekilir. Ayrı, tıklama geçiren, odak çalmayan pencere; çentiğin hemen altında durur. Varsayılan açık, renk çentik zemini (`KoyNotchSurface`, siyah) ya da vurgu rengi, kalınlık elle 1–20 px (varsayılan 2). Tam ekranda çentikle birlikte gizlenir.
- **Açık çentik (D tasarımı, proje sahibi onayı 2026-11-14, kaynak: `docs/design/taslak/centik-d.html`):** H'nin yerini alır; aşağıdaki H maddeleri sayfaların içeriği için geçerli, çerçeve ve Ana için bu madde esastır.
  - **Çerçeve:** 620×352 (tuval 640×364 değişmedi). Tek üst satır (30 px) ve altında 292 px sayfa; alt sekme çubuğu yok. Üst satırın solunda saat, hava (simge ve sıcaklık; yer adı ipucunda) ve pil; tam ortasında Müzik (nota) / Ana (ev) anahtarı, parça varken notada yeşil nokta; sağında öbür sekmeler (yalnız simge, adı ipucunda, seçiliyken sayfa renginde), ince çizgi, Bildirim Merkezi ve "açık tut".
  - **Müzik ve Ana ayrı:** Ana sekmesinin iki yüzü var. Çentik her açılışta parça varsa (ve müzik kartı ayarda açıksa) Müzik'te, yoksa Ana'da açılır (`Core/Notch/NotchHomePage`). Müzik yüzü tam sayfa: 200 px kapak, başlık (iki satıra kadar), sanatçı, uygulama, sözler ya da ses çubukları, tam genişlik ince ilerleme (süreler altında), büyük beyaz oynat / duraklat. Süresi olmayan oynatımda (kick.com, Twitch) CANLI rozeti çıkar, ilerleme gizlenir, ileri / geri soluk kalır.
  - **Ana yüzü:** solda "Bugün" kartı (selamlama, gün ve tarih, hava: sıcaklık, durum, yer; çizgi; "SIRADAKİ · 10 sa 13 dk sonra" vurgulu kutusu ve sonraki iki etkinlik, tıklayınca Takvim o günde açılır; `EventAgenda.Upcoming`). Sağda Odak satırı (çalışırken halka, kalan süre, duraklat ve sonraki aşama; değilken "Odak başlat"), kulaklık kartı, tek Sistem kartı (işlemci, bellek, ağ; tıklayınca Sistem) ve tek satır hızlı başlat.
  - **Ortak dil:** bütün sayfa kartları tek nötr ton (`#18181B`, cam malzemede beyaz %6); sayfa rengi yalnız vurguda. Büyük yazılar `KoyNotchDisplayFont` (Segoe UI Variable Display, yarı kalın), gövde Segoe UI Variable Text.
  - **Kontrol:** ses ve parlaklık pil göstergesi gibi dolan 54 px kalın çubuklar (`ThickSlider`): içinde simge, ad ve yüzde; dolu kısımda yazı koyu. Sürükle, tekerlek, ok tuşları; ses simgesine tıklamak sessize alır.
  - **Kapak rengi:** kapakta en az üç ayrı ton varsa (Chrome logosu gibi) kart tek tona boyanmaz; nötr zemin üstünde renklerin köşelerden yumuşak karışımı çizilir (`CoverPalette.Blend`).
- **Açık çentik (H tasarımı, onaylı kaynak: `docs/design/source/CentikH.dc.html`):** 620×352 px (tuval 640×364), her sekmede aynı boyut. Üstte durum satırı, ortada 236 px yüksekliğinde sabit sayfa, altta ikonlu yazılı sekme çubuğu.
  - **Durum satırı:** solda "14:36 · Perşembe, 6 Kasım"; sağda hava (sıcaklık ve küçük yer adı, tıklayınca yenilenir; konum seçilmemişse "Konum seç" yazısı Koy penceresinin Çentik sayfasını açar), pil yüzdesi (yalnız pil varsa), Bildirim Merkezi düğmesi (Win+N) ve "çentiği açık tut" düğmesi (açıkken fare çıkınca kapanmaz; çentik kapanınca kalkar). Hava yalnız buradadır, Ana'da hava kartı yoktur.
  - **Sekmeler** `NotchTabs` listesinden üretilir, 7 küçük düğme (simge 16 px + 10,5 pt yazı); seçili sekmenin simgesi sayfa rengini alır. Sıra: Ana `#F4F4F5`, Odak `#FB7185`, Takvim `#38BDF8`, Raf `#FBBF24`, Pano `#A78BFA`, Sistem `#34D399`, Kontrol `#3B82F6`. Takvim rengi tasarımda yoktu, diğerlerinden ayırt edilsin diye seçildi (`KoyNotchAccentCalendar`). Sekmelere tekerlekle de gidilir. Ayarlarda Ana her zaman açık, öbürleri tek tek kapatılır; sıra sabittir. Pano ayrıca "Pano geçmişi" ayarı kapalıyken görünmez.
  - **Ana:** solda müzik çalıyorsa müzik kartı (kapak, ad, sanatçı, ilerleme, oynat düğmeleri), çalmıyorsa günün dilimine göre selamlama + büyük saat + gün tarih; zamanlayıcı çalışıyorsa kartın altında "Odak · 18 dk kaldı" satırı (tıklayınca Odak açılır). Sağ sütun tasarımdaki gibi ama kulaklık kartı olmadan (Bluetooth pil verisi servisi yok, sonraki iş): üstte yan yana CPU / RAM kartı (yüzde, çubuk, en çok kullanan uygulama, kullanılan / toplam bellek) ve ağ kartı (ağ adı, ↓ / ↑ hız), altta hızlı başlat şeridi (uygulama simgesi, tıklayınca başlar, "+" ile dosya / uygulama seçilip eklenir, sağ tıkla kaldırılır; en çok 8). Kulaklık kartı gelince CPU / RAM ve ağ satırı bir satır küçülür, kart en üste girer.
  - **Odak:** solda Odak · Mola · Sayaç · Kronometre alt sekmeleri, ilerleme halkası, büyük süre, "1 / 4 tur" (Pomodoro turu), sıfırla, başlat / duraklat ve (Odak / Mola'da) sonraki aşamaya geç. Sağ kart sekmeye göre: Odak / Mola için görev listesi ("Bugün" kartı: tamamlanan üstü çizili, sıradaki vurgulu ve "şimdi", saatli görevler, satıra tıklayınca tamamla, × ile sil; altta başlık + isteğe bağlı saat (14:30) ve +; "Gün · Hafta · Ay" seçicisi bugünü, haftayı (Pzt-Paz) ya da ayı listeler, hafta ve ayda satırda gün de yazar; yeni görev hep bugüne eklenir), Sayaç için süre (‹ › ve hazır süre düğmeleri), Kronometre için tur düğmesi ve turlar. Aynı anda tek zamanlayıcı çalışır; birini başlatmak çalışanı duraklatır; bitince Peek ve titreme.
  - **Takvim:** solda ay ızgarası (olan günlerde nokta, bugün vurgulu, tıklayınca gün seçilir) ya da hafta satırları, üstte ‹ bugün › ve Ay · Hafta · Gün seçici; sağda seçili günün etkinlikleri, altta başlık + saat + ile yerel etkinlik ekleme (× ile silme). Gün görünümünde sol kart kalkar, gündem tam genişlik olur. Etkinlikler `events.json` dosyasında, bütün monitörlerde ortaktır; Google / Outlook yok.
  - **Raf:** "Raf · 4 öğe", Temizle, öğe kutucukları (uzantı rozeti, ad, kaldır; çift tıklayınca açılır, sürüklenince dışarı verilir) ve "Buraya bırak" kutusu. Raf, çentiğe dosya bırakılınca kendiliğinden açılır.
  - **Pano:** arama kutusu, Tümü · Sabit · Bağlantı · Renk · Kod süzgeçleri, Temizle (sabitler kalır) ve 3 sütunlu kart listesi ("Tür · zaman" ya da "· sabit", metnin ilk satırları, renkte örnek). Karta tıklayınca öğe panoya geri yazılır (kısa süre "Kopyalandı"), karttaki iğne sabitler / çözer, çöp kutusu siler. Altta "Yalnız metin, bağlantı, renk ve kod; son 50 öğe; sabitlenenler kalır." Servis yalnız Koy penceresi › Çentik › "Pano geçmişi" açıkken kurulur; kapalıyken pano dinlenmez ve sekme görünmez.
  - **Sistem:** iki halka (işlemci yüzdesi ve en çok kullanan uygulama; bellek yüzdesi ve "9,2 / 16 GB"), ağ kartı (ağ adı, ↓ / ↑ hız) ve "Koy'un kendisi" belleği (Görev Yöneticisi "Bellek" ile aynı ölçü). Veri servisi yalnız çentik açıkken ve Sistem ya da Ana görünürken çalışır; sekme değişince ya da çentik kapanınca bırakılır.
  - **Kontrol:** Wi-Fi, Bluetooth, Rahatsız Etme, Uyanık tut döşemeleri (tam genişlikte tek satır; açık döşeme mavi; Uyanık tut basınca uykuyu ve ekran kapanmasını engeller, alt satır Kapalı / Açık / Odak sırasında; döşemeler sürüklenerek yeniden sıralanır, sıra ayarlarda saklanır) ve ses / parlaklık kaydırıcıları. Wi-Fi ve Bluetooth döşemeleri bölünmüştür: sol bölüm aç/kapa, sağda dar bölümde ok (hover'da parlar, basınca vurgulanır). Ok, çentik içeriğini (sekme çubuğu kalır) liste sayfasıyla değiştirir: başlıkta geri oku, ad ve aç/kapa anahtarı; altta küçük "Diğer Wi-Fi / Bluetooth ayarları" bağlantısı (`ms-settings:`). Wi-Fi satırı: sinyal çubukları, ad, kilit; bağlı ağ üstte "Bağlı, güvenli" ve "Bağlantıyı kes"; kayıtsız güvenli ağda satır içi şifre kutusu; konum izni yoksa açık mesaj ve konum ayarı bağlantısı. Bluetooth satırı: tür simgesi, ad, "Bağlı" / "Bağlı değil", pil; ses cihazlarında Bağlan / Bağlantıyı kes düğmesi, diğerlerinde satır Windows ayarlarını açar. Sağdaki "Bağlı cihazlar" kartı (ad + pil) Bluetooth radyosu varsa görünür. Ana'nın sağ sütununda bağlı ses cihazı varsa üstte kulaklık kartı çıkar (yoksa yer kaplamaz).
  - Eski Müzik ve Durum sekmeleri kalktı (müzik ve durum Ana ile durum satırına girdi). Eski Takvim sekmesi H içinde yeniden geldi; eski paneldeki Pomodoro, zamanlayıcı ve kronometre araçları artık yalnız Odak sayfasındadır.
- **Kapalı ve Peek:** kapalı çentikte yalnız saat ve pil durur; üzerine gelince (Peek) tarih ve ağ simgesi (ve Bluetooth) de görünür, kapalı çentik kalabalıklaşmaz. Varsayılan açılma üzerine gelincedir: çentik Peek'e uğramadan doğrudan açılır. Koy › Çentik'te "Tıklayınca" seçilirse önce Peek görünür.
- **Kısa bildirimler (Peek):** "Pomodoro bitti", "Şarj tamamlandı", "Kulaklık bağlandı" gibi.
  - **Windows bildirim kartı:** Windows bildirimleri çentikte kart olur (ayar: Bildirimleri çentikte göster). Bilinen kısıt: Windows 11 Rahatsız etmeyin düğmesi tek başına algılanmıyor (belgelenmiş API yok); kartlar Odaklanma oturumunda ve sunum modunda susar.

### 0.3 Grafit Ada (önizleme, Koy › Çentik › Davranış › "0.3 görünümü", varsayılan kapalı)
Kaynak: `docs/design/source-03/GrafitKaro.dc.html` (C2 · Grafit Ada, karolu; 0.3 tasarım kaynakları ayrı bir belge PR'ıyla gelir). Bayrak açıkken:
- Ekrandan 10 DIP ayrık yüzen ada (biçim ayarı yok sayılır); kapalı, Peek, gösterge ve kart tam hap, açık çentik 40 DIP köşe. Tuval 640×364 aynı (AGENTS #13).
- Ada #131214, içte 1 px üst ışık (beyaz %10). Sayfa kartları kabarık karo #1C1B1E: üstte 1 px ışık, altta 2 px düz gölge çizgisi (siyah %50). Karo üstündeki düğme ve çipler #2A2729.
- Müzik karosu: kapak renginden durgun radyal sızıntı (kapağın olduğu soldan, %16 → %7 → 0); akan lekeler çizilmez.
- Oynatıcı düğmeleri kabarık hap; Müzik / Ana anahtarı ve yan sekmeler içe gömük oyukta (#0E0D0F), seçili sekme kabarık.
- İki etkinlik: müzik çalarken zamanlayıcı da çalışıyorsa süre halkası adanın sağında ayrık kabarcıkta (adanın içinden yayla ayrılır; tıklayınca Odak).
- Hareket: tek şekil (genişlik, yükseklik, köşe aynı ω), kritik sönümlü yay (geri sekme yok, ~0,5 sn), yarıda yön değişince hız korunur, en çok 60 fps; içerik 35 ms arayla 220 ms solma + 8 DIP kayma.
- Windows 10'da ışık, gölge çizgisi ve kapak sızıntısı yok (düz renk). DropShadowEffect / BlurEffect yok.

## Arama paneli
- `Win+Shift+Q` ile açık çentiğin içinde açılır, tuval büyümez (AGENTS #13). Durum satırı, sayfa ve sekmeler o sırada gizlidir.
- Üstte arama çubuğu (yardım, yazı alanı, son aramalar, ayarlar, açık tut), altında kategori başlıklı liste. Uygulamalar hep en üstte, dosyalar hep en altta, aradaki kategoriler önem sırasıyla dizilir. En çok 15 satır; sığmayanlara kaydırılır.
- Seçili satırda eylem düğmeleri görünür. Kapat, yeniden başlat ve oturumu kapat ikinci Enter ile çalışır.

## Koy penceresi
- 880 px genişliğinde, orta boy bir pencere.
- Pencereyi kapatmak Koy'u kapatmaz. Çıkış yalnız sağ alttaki Koy menüsünden ya da pencerenin sol altındaki "Koy'dan çık" düğmesinden yapılır.
- Sol menüde sekiz sayfa vardır:

| Sayfa | Ayarlar |
|---|---|
| Genel | Windows açılınca başlat; Windows görev çubuğunu gizle; arayüz dili; güncellemeleri otomatik denetle; kanal (Kararlı / Önizleme); Şimdi denetle |
| Çentik | Çentiği göster; ne zaman görünsün (Her zaman / Akıllı / Fareyle); tam ekranda gizle; boştayken ne gösterilsin (Saat ve pil / Yalnız saat / Hiçbiri); müzik çalarken kapak ve dalga; ses göstergesi; parlaklık göstergesi; Windows'un kendi göstergesini gizle (deneysel); paneller (Odak, Raf, Kontrol tek tek kapatılır; Ana her zaman açık, sıra sabit); açılma (Üzerine gelince / Tıklayınca); boyut |
| Dock | Dock'u göster; biçim (Yüzen / Tam genişlik); pencere yaklaşınca (Yer ayır / Aşağı yapış / Pencereden çekil / Hep gizli / Hep havada; tam genişlikte yalnız Her zaman göster / Otomatik gizle); tam ekranda gizle; alt kenardan aç; geri çıkma gecikmesi; simge boyutu; büyütme efekti; çalışan göstergesi (Nokta / Çizgi); pencereleri grupla; bildirim rozetleri; Başlat düğmesi; Başlat simgesi (Koy varsayılan / Windows / Özel PNG, JPG, ICO; yalnız Başlat düğmesi açıkken görünür); klasörler; son kullanılanlar yığını; sistem tepsisini dock'ta göster (varsayılan açık; yalnız Windows görev çubuğu gizliyken etkili); pencere önizlemesi ve gecikmesi |
| Ekranlar | Bağlı monitörler gerçek yerleşimiyle bir haritada kartlar olarak görünür; karta tıklayınca o ekranın ayarları açılır ("Tanımla" ekranın üstünde numarasını kısa süre gösterir). Ekran başına: çentik ve dock açık/kapalı, dock'ta yalnız o ekrandaki pencereler. Yeni bağlanan ekranda ne gösterilsin (Çentik ve dock / Yalnız çentik / Hiçbiri); varsayılan Çentik ve dock: ayarlar ekran başına baştan yapılmaz, genel ayarlar her ekrana uygulanır, kapatmak isteyen o ekranı seçip kapatır. Ayarlar kararlı bir monitör kimliğine bağlıdır; ekran çıkarılıp takılınca ayarı geri gelir. Gerçek çok monitörlü ve karışık DPI'lı donanımda henüz elle denenmedi. |
| Görünüm | Tema (Sistem / Koyu / Açık); vurgu rengi; Windows vurgu rengini kullan; malzeme (Katı / Buzlu / Cam), açık çentik malzemeyi izlesin, okunabilirlik koruması; köşe yuvarlaklığı; animasyon (Sakin / Normal / Hızlı / Kapalı); Windows'un "animasyonları azalt" ayarına uy |
| Kısayollar | Çentik, Raf, Dock, Koy menüsü ve oynat/duraklat için genel kısayollar; satıra tıklayıp tuşlara basarak değiştirilir. Varsayılanlar `Ctrl+Alt+N`, `R`, `D`, `K`, `Space`. Windows'un ayırdığı (Alt+Tab, Win+harf vb.) ya da başka uygulamanın tuttuğu bir kombinasyon kaydedilmez ve sebebi satırda gösterilir. Çentikte tekerlek (Panel değiştir / Ses); dock'ta orta tık (Yeni pencere / Kapat) |
| Performans | Bellek göstergesi (100–150 MB hedefine karşı, 200 MB'a kadar kabul); pil tasarrufunda animasyonları azalt; pil tasarrufunda müzik dalgasını durdur; hava durumunu yenileme sıklığı; ses görselleştirici (deneysel) |
| Hakkında | Sürüm ve lisans (GPLv3); güncellemeleri denetle; tanılama bilgisini kopyala; **Windows görev çubuğunu geri getir** (acil durum düğmesi); ayarları sıfırla; kaynak kodu; **Koy'u kaldır** (yalnız kurulu sürümde etkin) |

- **Koy'u kaldır:** Hakkında'daki düğme pencerenin üstünde bir onay kartı açar: neyin silineceği, "Ayarlarımı sakla" kutusu (varsayılan işaretli; kapatılırsa ayar ve raf da silineceği kırmızıyla yazılır), görev çubuğunun hemen geri geleceği bilgisi, İptal / Kaldır. Kaldır; görev çubuğunu geri getirir, gerekirse verileri siler, Velopack kaldırıcısını başlatır ve Koy'u kapatır. Kurulu olmayan (geliştirme ya da taşınabilir) sürümde düğme kapalıdır ve "Yalnız kurulu sürümde kullanılabilir" yazar. Windows'un "Yüklü uygulamalar" sayfasından kaldırmada onay ekranı yoktur (Velopack bunu iptal edilemez ve süre sınırlı bir kancayla çağırır); orada ayarlar silinmez.
- **Sağ alt menü:** Koy simgesi dock açıkken dock'un sağ ucunda, dock kapalıyken Windows bildirim alanında durur. Menüde şunlar var:
  - Çentik ve Dock için aç/kapa düğmeleri
  - Koy penceresini aç
  - 1 saat duraklat
  - Koy'dan çık
- **İlk açılış:** üç adımlık bir kurulum. İkinci adımda kullanıcı seçer: Çentik ve dock / Yalnız çentik / Yalnız dock.

### 0.3 Grafit Ada (önizleme, Koy › Görünüm › "0.3 görünümü", varsayılan kapalı)
Kaynak: `docs/design/source-03/KoyGenel.dc.html`, `KoyCentik`, `KoyDock`, `KoyGorunum`, `KoyEkranlarKisayollar` (PR #225). Ekran görüntüleri: `docs/screenshots/koy-grafit-03/` (`Koy.UiSnapshots --scene koy-grafit`). Bayrak (`AppearanceSettings.GraphiteWindow`) kapalıyken yukarıdaki pencere aynen kalır; Grafit öğeleri hiç oluşturulmaz. Açılınca aynı pencere yerinde yeniden düzenlenir (kapatınca eski hâline döner, yeniden açmak gerekmez):
- **Altı sayfa (Burhan, 2026-11-29):** Genel (+ Performans), Çentik, Dock, Görünüm (+ Eklentiler/mağaza), Ekranlar ve kısayollar (+ Dikte), Hakkında (+ geliştirici kipinde açılır "Gelişmiş" ham ayar listesi). Tuvaldeki Genel kartı Hakkında'yı Genel'e katıyor; uygulamada Hakkında ayrı sayfa kalır. Eski 11 sayfa aynı dizinlerle durur, yalnız gruplanır (`Core/Appearance/KoyWindowGraphite.Sections`); hiçbir ayar silinmedi.
- **Sayfa içi:** üstte canlı önizleme ve küçük resimli seçenek kartları, ardından alt sekmesiz satırlar, en altta açılır **Gelişmiş** bölümü: bugünkü alt sekmeler (Davranış, Görseller, Paneller, Arama…) bütün satırlarıyla buraya taşındı (Burhan, 2026-11-29). Kartlar aynı ayarları yazar; ayarın tam satırı Gelişmiş'te kalır (arama oraya gider ve bölümü açar).
- **Canlı önizleme:** Çentik'te mini çentik (biçim, kapalı arka plan, boştaki içerik), Dock'ta örnek pencereli mini dock (biçim, grup karoları yalnız 0.3 dock açıkken, "Pencere yaklaşınca" yalnız kapsülde, gösterge), Görünüm'de mini masaüstü (tema, malzeme opaklığı, köşe; "Windows 10 düz" düğmesi aynı seçimi ışıksız gösterir). Karta gelince (ya da klavye odağı) önizleme seçim yapılmadan değişir, ayrılınca seçili değere döner; sağ altta "Seçili / Üzerine geldin". Örnek saat sabittir (boşta iş yok). Ekranlar'ın bugünkü monitör haritası iki monitörlü haritadır, ayrıca eklenmedi.
- **Kabuk:** 228 DIP kenar menü (#111012): marka + 0.3 rozeti, içe gömük arama oyuğu (#0E0D0F), üç hızlı arama çipi, "Yalnız değişenleri göster", altı sayfa (seçili kabarık #2A2729), altta güncelleme ve kabarık "Koy'dan çık". Ada #131214, satırlar kabarık karo #1C1B1E (Windows 11'de üstte 1 px ışık, altta gölge çizgisi), denetimler #2A2729; metin #F5F4F2 / #ACA8A2. Satır 12, denetim 10 DIP köşe (köşe ayarı izler). Açık tema tasarımda yok: aynı katman sırası açık tonlarla türetildi (gözden geçirilecek).
- **Arama:** sonuçlar içerik alanında tek karoda; her satırın sağında sayfa rozeti ("Çentik › Gelişmiş").
- **Hareket:** Gelişmiş açılış 240 ms, kapanış 180 ms (boy, saydamlık, 8 DIP kayma, ok dönüşü); anahtar kayması 210 ms; önizleme şekilleri ~320 ms. Hepsi kritik sönümlü `Spring` (geri sekme yok), en çok 60 kare/sn, kare döngüsü yalnız hareket varken (`Graphite/KoyGraphiteMotion`). Hız Kapalı / animasyonları azalt / pil tasarrufunda anında.
- Windows 10'da ışık ve gölge çizgisi yok (düz ton, ince kenar). DropShadowEffect / BlurEffect yok. Saydam malzemede ada pencere tonuyla akriliğe açılır, karolar daha opak kalır (Cam %88, Buzlu %94).
- **Henüz yok:** tuvaldeki Genel bellek + sürüm karosu, Görünüm'deki vurgu noktaları ve hareket hızı satırı ayrı karta çıkmadı (Gelişmiş'te bugünkü satırlar); "Gelişmiş ayarları göster" açıklaması hâlâ "sol menü" diyor; tasarımdaki anahtar sıkışma (scaleX) yok.

## Açık sorular
- Dock'taki ayırıcı ve klasörler kesin değil. Ayardan kapatılabilir olacak.
- Varsayılan "pencere yaklaşınca" davranışı Yer ayır (Windows görev çubuğu gibi dock hep görünür); Burhan'ın elle testinde istendi, ayardan değişir. Kayıtlı ayar göçle değiştirilmez.
- Kısayol varsayılanları (`Ctrl+Alt+harf`) Windows'un `Win+harf` kısayollarıyla çakışmaz; yine de başka bir uygulama aynı kombinasyonu tutuyorsa kullanıcı değiştirir.
