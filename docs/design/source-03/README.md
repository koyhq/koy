# 0.3 tasarım kaynakları (Grafit Ada)

Asıl kaynak Claude Design tuvali: https://claude.ai/artifact/Dhk5aNvstSiobJEus8RcWY. Bu klasör, tuvale erişemeyen ajanlar (Antigravity, Codex) görüp düzenlesin diye oradan alınmış bir kopyadır.

- **Görmek:** `python docs/design/build.py --source source-03 --out index-03.html`, sonra `docs/design/index-03.html` dosyasını tarayıcıda aç. İnternet gerekmez.
- **Düzenlemek:** `*.dc.html` dosyalarını düzenle, aynı komutla yeniden üret. Biçim: `{{ad}}` yalnız `renderVals()` içindeki bir değere bakar (ifade yazılmaz), döngü `<sc-for>`, koşul `<sc-if>`, olaylar `onClick="{{fn}}"`. Stiller `<helmet><style>` içinde, her kart kendi kökünde çizilir.
- **Galerideki sınır:** buradaki küçük çalışma zamanı her durum değişiminde kartı baştan çizer. Bu yüzden hover ve açılış zıplaması çalışır, ama genişlik ve opaklık geçişleri (nokta → çizgi uzaması, çentik büyümesi) atlayarak gelir. Gerçek hareket tuvalde görünür.
- **Tuvale geri dönüş:** burada değişen dosyaları Claude tuvale yayınlar. Değiştirdiğin dosyaları kasada `projects/koy/Last-Session.md` kartına yaz.
- **Kurallar:** `projects/koy/Kararlar.md` (0.3 maddeleri). Kısaca: ada #131214, kabarık karolar #1C1B1E, bulanıklık ve gölge efekti yok (gölge 2 px düz çizgi), saat/pil/ağ çentikte (ilke 1), yay en çok 600 ms.
