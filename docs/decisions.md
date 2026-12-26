# Kararlar ve dilim planı

## Kararlar
- 2026-12-20: .NET 10 SDK (10.0.405) kuruldu; hedef `net10.0` / `net10.0-windows`. Sürüm `global.json` ile sabit.
- 2026-12-20: Çalışma kod adı `FileBench`.

## Dilim 1
Plan: iki kurgusal proje, tek izlenen test klasörü, üç örnek dosya. Gerçek taşıma yok.

Bitti ölçütü:
- Yeni dosya listede bir kez görünür.
- Biri gerekçeli öneri alır, biri bekletilir, biri taşınmadan iki koleksiyona bağlanır.
- Tek dosyanın taşıma planı önizlenir; hedefte aynı ad varsa plan engellenir.
- Derleme ve testler geçer; denetçinin açık kritik bulgusu yoktur.
- Ekran iki dil ve iki temada kontrol edilir.

## Sonraki kararlar (2026-12-20)
- Tasarım yönü: A (Manşet) ve C (Rota) karışımı.
- Bağlı/bekletilen dosya kaydedilip yenisiyle değiştiğinde varsayılan olarak sorulur. Kullanıcı seçtiği klasör veya koleksiyonlarda bağın otomatik aktarılmasını açabilir. Yalnız bağları etkiler, dosya taşımaz. (Dilim 2)
- Test paketleri onaylandı: xunit, xunit.runner.visualstudio, Microsoft.NET.Test.Sdk. Testler: `tests/FileBench.Tests` (geliştirici), `tests/FileBench.SafetyTests` (denetçi).
- Görsel yön onaylandı: G (Cam Tezgâhı), `design/directions/g-karisim-4.html` ve `design/system.md`.
- Dilim 1 arayüzü: Gelen Kutusu, önizleme, bağla/beklet/yok say, taşıma planı onay ekranı (son onay düğmesi "sonraki sürümde" notuyla kapalı), TR/EN, koyu/açık, boş ve hata durumları. İlk açılış, sürükle-bırak, akış animasyonu ve geri al Dilim 2. Planda olmayan elle bağlama, kullanıcı onaylayana kadar eklenmez. (Ana oturumun varsayımı; kullanıcı değiştirebilir.)

## Kullanıcı ekran geri bildirimi (2026-12-20)
- TR/EN düğmesi beğenilmedi; kullanım zorluğu var.
- Oval/hap butonlar beğenilmedi.
- Alttaki Taşı/Bağla/Beklet/Yok say çubuğu beğenilmedi.
- Öneri dışında kullanıcı istediği hedefi de seçebilmeli (elle bağlama ve elle taşıma hedefi). Dilim 1 kapsamına alındı.
- Sürükle-bırak ve animasyonlar Dilim 2'den Dilim 1'e alındı; onlarsız akış anlaşılmıyor.
- Gerçek taşıma hâlâ yok.
- Kararları (bağla/beklet/yok say) geri alma da Dilim 1'e alındı (kullanıcı onayı).
- H seçimleri: karar alanı 2 (hedefte karar; alt çubuk kalkar), dil/tema C (başlık çubuğunda iki açılır liste; Windows'u izle dahil), ana ekranda yollar kısaltılır ve 'Tam yol' ile açılır, onay ekranında her zaman tam. Kaynak: `design/directions/h-duzeltmeler.html`.
- `design/directions/i-ayarlar.html` onaylandı ("beğendim"). Tema varsayılanı açık (kullanıcı kararı).
- Ana oturum önerileri uygulanıyor (kullanıcı ayrıca yanıtlamadı): "Projeye ekle" ifadesi; ekleme kısayolu `E` (EN `A`); henüz çalışmayan ayarlar gizlenir; "Windows açılışında başlat" yok; dil/tema/hareket seçimi saklanır.
- Uygulamanın kendi ayar dosyasını (`%APPDATA%\FileBench`) güncellemesi "üzerine yazma yok" kuralının kapsamında değil; kural kullanıcı dosyaları içindir.

## Dilim 2 (2026-12-20, kullanıcı: "güzel devam edelim")
Dilim 1 ekranı onaylandı ve kapandı.
Sıra: (1) onaylı gerçek taşıma, (2) işlem günlüğü ve geri alma, (3) SQLite kalıcılık, (4) "eski dosyanın yeni hali mi?" ve otomatik aktarım, (5) ad/not araması.
Bitti: aynı isimli hedef ezilmiyor; taşınan dosya yeniden kutuya gelmiyor; yarıda kapanma sonrası sonuçlar doğru; denetçinin açık Kritik/Orta bulgusu yok. Taşımalar geliştirme boyunca yalnız geçici örnek klasörde.
- 2026-12-25 (kullanıcı onayı, denetçi Major bulgusu): otomatik aktarım yalnız aynı tam yolda, izlenen klasörde, aynı taramada kaybolmuş eski kayıt için yapılır; diğer her durumda sorulur. Bilinen sınır: aynı taramada eski dosya izlenmeyen yere taşınıp yerine yenisi gelirse katalog bunu ayırt edemez. Minor bulgu (yalnız notu olan kayıt notunu farklı dosyaya geçirir) açık; test kırmızı bırakıldı.
- 2026-12-26 (kullanıcı): uygulamanın adı Locus oldu. Proje, namespace, çözüm, exe ve pencere adları Locus. Veri klasörü `%APPDATA%\FileBench` ve `filebench.db` bilerek korundu: mevcut ayarlar ve veritabanı kaybolmasın. Exe ikonu `design/ilham/locus.ico`. Yayın: tek dosya, win-x64, masaüstüne kopya.
- Microsoft.Data.Sqlite 10.0.16 onaylandı ve `FileBench.Windows`'a eklendi (MIT; SQLitePCLRaw Apache-2.0; SQLite kamu malı).
- `design/directions/j-dilim2.html` onaylandı ("onay"): aramada İ/I/ı/i aynı, ş/ç/ğ ayrı; not en çok 500 karakter, yalnız uygulamada; arama sonucunda 'Gelen Kutusu’nda göster'; uyarı tek satır şerit; 'Taşındı' kartı.
