# Canlıya çıkış tamamlama sırası

Durum: Pilot çalışıyor; henüz canlıya hazır kararı verilmedi. Önceki doğrulama: 54 HTTP/MySQL kontrol grubu ve Pixel 7 üzerinde 11 ekran testi. Bunlar tüm cihazlar, operasyonlar ve güvenlik için eksiksiz onay değildir.

## 0 — Ortak yayın altyapısı

| İş | Mevcut durum / kanıt | Tamamlanma ölçütü |
|---|---|---|
| O1 Sunucu adresi | ApiConfig yerel 127.0.0.1 adresine sabitti. Debug/release ayrımı ve zorunlu HTTPS/DNS adresi kontrolü eklendi; debug derlemesi, birim testleri ve altı adres kontrolü geçti. Gerçek sunucu adresi hâlâ bekleniyor. | Gerçek HTTPS alan adı, staging API ve imzalı release cihaz testi; yerel adrese release üretilememesi. |
| O2 Canlı doğrulama göndericileri | Program.cs yalnız DevelopmentEmailSender ve DevelopmentPhoneVerificationSender kaydediyor; ikisi Development dışında hata veriyor. | Seçilen sağlayıcıyla kayıt, tekrar gönderim, şifre sıfırlama ve telefon doğrulama; hata/limit testleri. Şifre/anahtar kaynak koduna girmez. |
| O3 Dağıtım ve işletim | Depoda dağıtım/Production yapılandırması ve çalıştırılmış kurtarma tatbikatı kanıtı bulunmadı. | Sunucu/domain/TLS, migration planı, otomatik yedek ve başarılı geri yükleme, izleme/uyarı ve geri alma tatbikatı. |
| O4 Yayın paketi | Debug APK doğrulandı; mağaza imzası ve yayın adımları henüz doğrulanmadı. | Güvenli imzalama, sürümleme, release paket testi, mağaza beyanları ve gizlilik metni incelemesi. |

## 1 — Önce müşteri

| Sıra | İş | Mevcut durum / tamamlanma ölçütü |
|---|---|---|
| M1 | Gerçek kayıt ve hesap kurtarma | O2 engeline bağlı. Gerçek e-posta/SMS ile kayıt → doğrulama → giriş → şifre sıfırlama tamamlanmalı. |
| M2 | Sipariş öncesi teslimat uygunluğu | Şehir filtresi var; teslimat hizmet alanı/ücreti garantisi değil. Seçili adrese gerçek teslimat yöntemi, uygunluk, ücret ve açıklayıcı engel gösterilmeli. Üreticinin kendi teslimatı korunmalı. |
| M3 | Gerçek ödeme ve sipariş toplamı | Yeni siparişlerde yalnız kapıda nakit etkin; online tahsilat yok. Kullanıcı kararı: kapıda nakit + online ödeme; yeni siparişlerde kapıda kart sunulmayacak. Online sağlayıcı seçimi/başvurusu kullanıcı tarafından sonraya bırakıldı. Yeni siparişlerden kapıda kart kaldırıldı; eski kayıtların gösterimi korundu. Online sağlayıcı henüz bağlı değil; desteklenmeyen yöntemler çalışır gösterilmemeli. Kurye ücretini kimin tahsil ettiği netleşmeli. |
| M4 | İptal, iade, destek | Temel iptal ve demo geri dönüş var. Kurallı Destek Merkezi müşteri sipariş durumunu mevcut API’den okuyor; Pixel 7’de test siparişi Pending → Accepted → Preparing → Ready → OutForDelivery → Delivered boyunca doğrulandı. Gerçek müşteri talebi kaydı, destek ekibi iletişimi ve para iadesi/mutabakat akışı henüz tamamlanmadı. Talep → yönetici çözümü → müşteriye durum görünmeli. |
| M5 | Hesap ve veri işlemleri | Hesap silme/veri talebi uçları ve kullanıcı akışı incelemede bulunmadı. Saklanması gereken kayıtların politikası belirlenerek hesap kapatma, oturum iptali ve veri talepleri tasarlanmalı. Gizlilik/aydınlatma metinleri uzman incelemesinden geçmeli. |
| M6 | Bildirim ve cihaz dayanıklılığı | Sipariş ekranında ön planda yenileme var; arka plan bildirimleri yok. İzin reddi, bağlantı kesilmesi, çift tıklama, uygulama kapat/aç, erişilebilirlik ve farklı ekran boyutları ayrıca test edilmeli. |

## 2 — Sonra üretici

| Sıra | İş | Mevcut durum / tamamlanma ölçütü |
|---|---|---|
| Ü1 | Başvuru ve belge incelemesi | ComplianceProfile alanları var; vergi/gıda kayıt alanları resmi doğrulama anlamına gelmiyor. Gerekli belge politikası ve sorumlu inceleyici belirlenmeli; eksik belge, tekrar başvuru ve askıya alma denenmeli. |
| Ü2 | Satışa açılma koşulları | OrderService uyumluluk alanlarını zorunlu satış şartı olarak kullanmıyor. Onay/uyumluluk/ödeme statülerinin hangilerinin satışa engel olduğu kararlaştırılmalı; doğrudan API çağrılarıyla da uygulanmalı. |
| Ü3 | Gerçek teslimat devri | Kendi teslimatı ve dış teslimat demosu var. Firma seçildiğinde uygunluk, fiyat, sipariş devri, hata/tekrar, iptal ve sağlayıcı olayları bağlanmalı; kendi filomuz kurulmayacak. |
| Ü4 | Kazanç ve mutabakat | PaymentAccountReference altyapısı var, canlı ödeme hesabı ve hakediş kanıtı yok. Komisyon, tahsilat, iptal/iade ve üreticiye aktarım kayıtları tutarlı olmalı. |
| Ü5 | Ürün ve operasyon kontrolleri | Stok/kapasite ve saat altyapısı var. Alerjen, birim, ön sipariş, gece saatleri, ürün gizleme ve belge askısında mevcut siparişler için ek senaryolar tamamlanmalı. |

## 3 — Son olarak yönetici

| Sıra | İş | Mevcut durum / tamamlanma ölçütü |
|---|---|---|
| Y1 | Onay süreci ve işlem geçmişi | Temel başvuru ve kullanıcı ekranları çalışıyor. Belge kontrolü, gerekçeli red/askı, kim-ne-zaman kaydı ve yetki sınırları uçtan uca doğrulanmalı. |
| Y2 | Teslimat operasyonu | Yalnız demo çalışıyor; canlı istek sağlayıcı yoksa 503 dönüyor. Gerçek firma adaptörü, tekrar güvenliği, bildirim doğrulama ve kayıp olay mutabakatı gerekir. Firma anlaşması sonraki aşamada. |
| Y3 | Müşteri destek/uyuşmazlık ekranı | Destek kaydı ve gerçek iade yönetimi bulunmadı. M4 ile birlikte talep sahipliği, durum, not ve denetim izi eklenmeli. |
| Y4 | Yönetici hesap güvenliği | Rol ve pasif hesap kontrolleri test edildi. Canlı yönetici hesap açma/kurtarma ve ek doğrulama politikası, denetim kaydı ve erişim incelemesi tamamlanmalı. |
| Y5 | Canlı işletim panosu | Hata uyarıları, başarısız ödeme/teslimat, kuyruk takibi ve yedekten kurtarma görünürlüğü henüz doğrulanmadı. Sorumlu kişi ve müdahale adımları tanımlanmalı. |

## Ertelenebilen özellikler

Açık uçlu LLM sohbeti, kampanya/kupon, gelişmiş analiz, canlı kurye GPS ve çok şehirli büyüme ilk pilotun çalışması için zorunlu değildir. Mevcut asistan ürünleri sıralayan yönlendirmeli akıştır. Bunlar canlıya çıkış engelleriyle karıştırılmamalı.

## Çalışma kuralı

O1 → M1–M6 → Ü1–Ü5 → Y1–Y5 sırasıyla ilerle. Her işte backend kuralı, rol/sahiplik kontrolü, hata durumu ve ilgili Android ekranını birlikte doğrula. Sağlayıcı/domain/operasyon kararı gerektiren bir madde beklerken diğer bağımsız kod işleri devam edebilir. Seçilmemiş firmaya veya ödeme sağlayıcısına çalışır bağlantı varmış gibi gösterme. Production ortamında demo açma.

## Bu tur tamamlanan ve doğrulanan işler

- O1 kod hazırlığı: debug yerel adresi korundu; release sunucu adresi Gradle özelliği/ortam değişkeninden alınır. Eksik, HTTP, localhost HTTPS, sayısal IP HTTPS ve sorgu parametreli adres reddedildi; örnek HTTPS DNS adresinin biçimi kabul edildi. Örnek adrese ağ bağlantısı veya gerçek dağıtım yapılmadı.
- M3 ilk adım: yeni kapıda kart siparişi reddedilir ve seçenek Android'den kaldırılmıştır. Tarihi kayıtlar okunabilir. Online sağlayıcı seçimi/başvurusu kullanıcı kararıyla ertelendi; online ödeme çalışır gösterilmez.
- Güncel koşu: 55 gerçek HTTP/MySQL kontrol grubu, Android debug uygulama/test paketi derlemesi ve birim testleri geçti. İki yeni ödeme politikası birim testi kapıda nakit iznini, bağlı olmayan yöntemlerin reddini ve eski kart siparişi etiketini kapsar. Önceki 11 Pixel 7 testi bu tur yeniden çalıştırılmadı.
- Gerçek HTTPS adresi, imzalı yayın paketi ve gerçek cihazdan canlı sunucu erişimi doğrulanmadan O1 tümüyle tamamlanmış sayılmaz.

## Yerel güncelleme ve destek kontrolü

- Güncelleme öncesi SQL yedeği ayrı MySQL veritabanına geri yüklendi ve 30 tablonun kayıt sayıları doğrulandı. İki migration kopyada ve geliştirme veritabanında uygulandı; mevcut kayıtlar korundu. Bu yerel tatbikat, canlı otomatik yedek/izleme kurulumunun yerine geçmez.
- #33 açıkça TEST olarak işaretlenmiş 1 TL kapıda nakit siparişidir. Üreticinin kendi teslimatı üzerinden hazır/yolda/teslim edildi yanıtları Pixel 7 Destek Merkezi’nde doğrulandı. Dış kurye firmasına veya ödeme sağlayıcısına istek yapılmadı. Test mutfağı, yemeği ve kategorisi satışa kapalı tutuluyor.
- Tamamlanmış test siparişinde eski/tekrarlı durum geçişleri ve müşterinin üretici işlemi yapması reddedildi; sipariş kaydı değişmedi.

- M6 kısmi tamamlama: Destek yanıtlarına kontrol tarihi/saati ve yenileme eklendi. Yerel API kapalıyken gerçek hata/yeniden deneme, çevrimdışı başlangıçta rol ekranlarının kapalı kalması ve kayıtlı oturumun bağlantı sonrası şifresiz sunucudan yeniden doğrulanması Pixel 7'de geçti. Sipariş listesine yönlendirme de doğrulandı. Arka plan bildirimleri, gerçek cihaz çeşitliliği, iptal/iade talep yönetimi ve gerçek sağlayıcı entegrasyonları hâlâ ayrı açık işlerdir.
