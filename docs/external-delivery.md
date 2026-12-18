# Dış teslimat mimarisi ve sunum modu

## Ürün kararı

HomemadeFood kendi kurye filosunu yönetmez. Kurye hesabı/onayı, müsaitlik, vardiya, kurye seçimi ve görev teklifi uygulamanın aktif ürünü değildir. Gerçek firma seçimi, görüşme ve sözleşme proje tamamlandıktan sonra yapılacaktır. Şu anda hiçbir firmaya çağrı yapılmaz.

Mevcut .NET / EF Core / MySQL ve Android yapısı korunur; bu ihtiyaç için mikroservis altyapısı eklenmez. Üreticinin kendi teslimatı ayrı seçenek olarak korunur. Dış teslimat açılmış siparişin saha durumlarını üretici eski teslim düğmeleriyle değiştiremez.

## Bugün çalışan akış

1. Yönetici kabul edilmiş/hazırlanan/hazır sipariş için demo teslimatı oluşturur.
2. API tek işlem içinde teslimat, demo referansı, olay geçmişi ve sipariş sürümünü kaydeder.
3. Yönetici demo sağlayıcı olaylarını sırayla ilerletir: Kurye bekleniyor → Kurye atandı → Kurye üreticide → Kuryeye teslim edildi / kurye yolda → Teslimat noktasında → Teslim edildi.
4. Teslim alma yalnızca yemek Ready olduğunda yapılabilir. Teslim alma siparişi OutForDelivery, teslim etme Delivered yapar.
5. İade Returning → Returned olur; sipariş Cancelled olur, teslim edilmiş sayılmaz ve otomatik finansal iade yapılmaz.
6. Taşıma iptali yemek siparişini kendiliğinden iptal etmez. İptal edilen taşıma üreticinin kendi teslimat düğmelerini bloke etmez.
7. Müşteri ve üretici yalnızca kendi siparişinin durumunu okuyabilir. Ekranlar öndeyken 15 saniyede bir yenilenir; canlı GPS veya arka plan bildirimi yoktur.

Demo ekranları **DEMO / Gerçek kurye çağrılmadı** bilgisini gösterir. İşletme adı bir kurye firması adı gibi sunulmaz. Demo bölgesi gerçek hizmet poligonu değildir ve aktif gerçek bölge olarak tanımlanmaz. Demo teslimat bedeli gerçek fiyat teklifi değildir; müşteriden yeni teslimat ücreti alınmaz.

## API sınırı

- GET `/api/ExternalDelivery/admin`: yönetici, sayfalı liste ve çalışma yetenekleri.
- GET `/api/ExternalDelivery/orders/{id}`: sipariş sahibi müşteri/üretici veya yönetici.
- POST `/api/ExternalDelivery/demo/requests`: yönetici, demo oluşturma.
- POST `/api/ExternalDelivery/demo/{id}/events`: yönetici, demo olayını ilerletme; beklenen sürüm gerekir.
- POST `/api/ExternalDelivery/requests`: canlı sağlayıcı bağlı olmadığı için 503 `PROVIDER_NOT_CONFIGURED` döner. Demo ile otomatik ikame edilmez.

Demo yazma uçları hem Development ortamı hem `Delivery:DemoEnabled=true` gerektirir. Production ortamında ayar yanlışlıkla açık olsa da demo yazılamaz. Development yapılandırmasında sunum için açık bırakılmıştır.

Eski filo controller'ları `[NonController]` ile HTTP ve Swagger'dan kaldırıldı; eski arka plan atama işçisi kaydı kaldırıldı. Android'de kurye menüsü ve rotası kaldırıldı; yönetici rotası dış teslimat ekranına yönlendirildi. Geçmiş tablolar ve eski kaynaklar veri kaybını önlemek için korunmuştur; bunlar aktif bir filo özelliği değildir. Eski filo cihaz testleri arşiv niteliğinde Ignore edildi; yeni cihaz test sınıfı `ExternalDeliveryInstrumentedTest`.

## Tutarlılık ve yetki

- Siparişe tek teslimat: mevcut benzersiz veritabanı kısıtı.
- Tekrarlanan oluşturma aynı kaydı döndürür.
- Aynı durum olayının tekrarı sürümü veya olay geçmişini çoğaltmaz.
- Eski sürüm ve sırasız geçişler 409; tanımsız durum 400.
- Durum ve sipariş güncellemesi, olay kaydıyla aynı Serializable SQL işlemi içinde yapılır.
- Olaylar yönetici kimliği, zaman ve önceki/sonraki durumla kaydedilir.
- Sahibi olmayan hesap teslimatı 404 alır. Müşteri ve üretici demo olayı yazamaz.
- Şifreler veya gerçek sağlayıcı anahtarları Android'e eklenmez.

Bu kontroller tam güvenlik denetiminin yerine geçmez.

## Gerçek firma seçildikten sonra yapılacak bağlantı

Demo olayını gerçek firma bildirimiymiş gibi kullanmayacağız. Her firma için backend'de bir sağlayıcı adaptörü uygulanacak: fiyat/uygunluk, gönderi oluşturma, sorgulama ve destekliyorsa iptal. Firma hesabı ve dokümanı olmadan çalışan bir canlı adaptör bulunduğu iddia edilmez.

Ağ çağrısı SQL işlemi içinde tutulmamalı. Gerçek gönderi talebi kalıcı Outbox kaydıyla aynı işlemde yazılmalı; çalışan görev bunu firmaya iletmeli. Belirsiz zaman aşımında yeni gönderi açmadan önce dış referansla sorgulama/mutabakat yapılmalı. Firma idempotency desteği ve sorgulama imkânı teknik sözleşmeden doğrulanmalı.

Gerçek callback uçları firma dokümanına göre imza/zaman doğrulamasıyla eklenecek. Dış olay kimliği ve sıra bilgisiyle Inbox kaydı tutulacak; aynı bildirim iki kez işlenmeyecek, eski olay tamamlanmış teslimatı geriye çevirmeyecek. Kaybolan bildirimler için sınırlı sorgulama/mutabakat görevi gerekecek. Bu gerçek ağ bağlantısı ve Outbox/Inbox işçisi henüz uygulanmış değildir; şu anki demo tamamen tek veritabanı işlemleriyle çalışır.

Sağlayıcı API anahtarları User Secrets veya canlı secret yönetiminde kalacak. Yalnızca gereken adres/telefon verileri aktarılacak. Firma teslimat kanıtı ile eski uygulama OTP akışı otomatik eşdeğer sayılmayacak. Finansal tahsilat, teslimat bedeli ve iade ayrı mutabakat süreçleri olacak.

## Doğrulama — 17 Aralık 2026

- 31 yeni model / temel sipariş kontrolü gerçek HTTP ve geçici MySQL üzerinde geçti.
- Demo kapalı ve canlı sağlayıcı yok senaryolarında 4 koruma kontrolü geçti.
- Android assembleDebug, assembleDebugAndroidTest ve testDebugUnitTest geçti.
- Yeni üç cihaz testi derlendi; Pixel 7 ADB'de görünmediğinden henüz çalıştırılmadı. Önceki filo ekran testleri bu yeni tasarımın kanıtı olarak kullanılmaz.
- Normal veritabanı önce SQL dosyasına yedeklendi. AddExternalDeliveryMode geçişi yalnızca üç alan ekler; veri silmez.

## Dayanaklar

- Sağlayıcı API ve imzalı bildirim örneği: https://banabikurye.com/business-api/doc
- Tekrarlanan olayların güvenli işlenmesi: https://learn.microsoft.com/en-us/dotnet/architecture/microservices/multi-container-microservice-net-applications/subscribe-events
- Outbox yaklaşımı: https://learn.microsoft.com/en-us/azure/architecture/databases/guide/transactional-outbox-cosmos (desen referansı; bu projede Cosmos DB kullanılmıyor).

## 17 Aralık doğrulama güncellemesi

Güncel koşuda 40 backend kontrol grubu ve Pixel 7 üzerinde 5 ekran testi geçti. Üreticinin kendi teslimatı ve müşterinin yorum taslağı/gönderimi native menülerden doğrulandı. Yorum işlemleri Serializable işlemle korundu; iç MySQL çatışmaları kontrollü karşılanır. Yayın manifestinde HTTP kapalı, debug ortamında yerel HTTP açıktır. Geçici test veritabanı ve giriş bilgileri temizlendi.


## Tamamlama güncellemesi

- Demo taşıma iptalinden sonra `/api/ExternalDelivery/demo/{id}/retry` ile sürüm kontrollü yeniden istek yapılabilir. Tekrar gönderilen aynı istek olayları çoğaltmaz; teslim alınmış/bitmiş yemek siparişi yeniden taşımaya açılamaz.
- `/api/ExternalDelivery/eligible-orders?page=N` yalnızca yeni taşıma açılabilecek, teslimat kaydı olmayan aktif siparişleri döndürür. Yönetici geçmişi ve uygun siparişler 50'lik sayfalarda gezilir.
- Favorilere eşzamanlı ekleme/silme çakışmaları kontrollü yanıt verir; benzersiz kullanıcı/yemek kaydı korunur.
- Son koşu: 47 backend kontrol grubu, Android'de 7 ekran testi. Ekran testleri ortak tema, navigasyon, kendi teslimatı, yorum ve iptal/yeniden isteme akışlarını kapsar.
- Gerçek kurye/e-posta/SMS sağlayıcı bağlantıları ve canlı ödeme, kullanıcı kararı gereği sonraki aşamadadır. Canlı sağlayıcı bağlı değilken gerçek gönderi talebi 503 döner.

## Şehir filtresi ve rol kontrolleri

Popüler yemek/işletme uçları isteğe bağlı `city` parametresini sıralama ve limitten önce uygular. Şehir verildiğinde boş/uzun değerler reddedilir; başka şehre otomatik dönüş yapılmaz. Parametre verilmezse önceki genel liste davranışı korunur. Şehir eşleşmesi kurye hizmet uygunluğu garantisi değildir.

54 HTTP/MySQL kontrol grubu ve güncel Pixel 7 paketinde 11 ekran testi geçti. Cihaz test hesabına kayıtlı teslimat adresi eklendi; test verileri geçici veritabanındadır.
