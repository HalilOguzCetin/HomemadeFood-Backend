# Destek talepleri: backend altyapısı

Müşteri ve üretici talepleri, yanıtlar ve yönetici durum değişiklikleri SupportTickets / SupportMessages tablolarında saklanır. Bu kayıtlar siparişi, teslimatı, tahsilatı veya iadeyi kendiliğinden değiştirmez.

- GET/POST `/api/Support/tickets`: kendi talepleri ve yeni talep.
- GET `/api/Support/tickets/{id}`: sahibi veya yönetici; son 50 mesaj. `beforeMessageId` önceki sayfayı getirir.
- POST `/api/Support/tickets/{id}/messages`: talep sahibi veya yönetici yanıtı.
- GET `/api/Admin/support-tickets`: yalnız yönetici; 20 kayıt/sayfa.
- PUT `/api/Admin/support-tickets/{id}/status`: yalnız yönetici; herkese görünen açıklama ve işlem geçmişi.

Durumlar: Open, InProgress, Resolved, Closed. Sahip yanıtı Resolved talebi yeniden Open yapar. Closed taleplere mesaj eklenmez; yönetici açıklamayla yeniden açabilir. Create ve mesaj/durum isteklerinde UUID `requestId`, değişikliklerde `expectedVersion` gerekir. Aynı UUID ile aynı içerik yinelenirse kayıt çoğalmaz; farklı içerik veya eski sürüm 409 verir.

Kullanıcı yalnız kendi talebini görür; aynı siparişin diğer tarafı dahi diğer kişinin talebini okuyamaz. İlişkili sipariş müşteri/üretici bağlamına göre sahiplik kontrolünden geçer. Boş veya aşırı uzun içerik reddedilir. Günlük yeni talep, açık talep ve saatlik mesaj sınırları vardır. Mesajlar eklenir; silme veya geçmişi değiştirme ucu yoktur.

Doğrulama: geçici gerçek MySQL veritabanı ve HTTP API koşusunda 68 kontrol grubu geçti; sahiplik, yönetici yetkisi, tekrar güvenliği, eşzamanlılık, kota, sayfalama ve siparişin değişmemesi bu koşuya dahildir.

**Tamamlanmayı bekleyen:** Android'de talep listesi/oluşturma/mesaj/durum ekranları ve üç rolün navigasyon bağlantıları. İstemci modelleri, Retrofit uçları ve ViewModel başlangıcı hazır; kullanıcı akışı henüz etkin değil. Yeni migration geliştirme veritabanına henüz uygulanmadı; uygulanmadan önce yeni SQL yedeği alınmalıdır. Gerçek destek personeli bildirimi, telefon, dış e-posta/SMS ve para iadesi bağlantısı bulunmuyor.

GitHub'daki C9 değişikliğiyle uyum: Android'de yönetici ekranı veya yeni yöneticiye özel destek API istemcisi eklenmez. Müşteri/üretici talep ekranları henüz eksik; yönetici yanıt/durum arayüzü Web Yönetim Paneli kapsamında tamamlanmalıdır.
