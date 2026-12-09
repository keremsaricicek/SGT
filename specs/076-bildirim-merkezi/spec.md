# Spec 076: Bildirim merkezi (uygulama içi)

Modül: Notifications (yeni) · Ekran: `admin.notifications` (publish) · Yapım listesi #34

## Kabul kriterleri
- KK1 Bildirim: tür (kapalı küme), önem (Info/Warning/Critical), başlık ≤ 120, gövde ≤ 500, hedef: tek kullanıcı VEYA izin kodu (o izne sahip herkes) VEYA tesis geneli. Kişisel veri yazılmaz.
- KK2 Kaynak olay idempotency: aynı `SourceEventId` + tür ikinci kez bildirim üretmez (inbox + benzersiz anahtar).
- KK3 Modüller `NotificationRequestedV1` (Notifications.Contracts) ile besler; ayrıca mevcut olaylar eşlenir: onay bekleyen comp (DirectCompChangedV1 PendingApproval), slot kumbara sayım eşik üstü (SlotDropCountedV1 OverThreshold), el ödemesi onaylandı (HandpayApprovedV1).
- KK4 Okundu/okunmadı kullanıcı başınadır (`notification_reads` append-only); toplu okundu işaretle; okunmamış sayısı. Okundu tekrarı etkisiz.
- KK5 Liste: kullanıcıya görünenler (kendi + izin eşleşen + genel), imleçli, filtre SQL'de; kullanıcının izinleri `IPermissionChecker` ile kontrol edilir.
- KK6 Elle duyuru (`publish`): tesis geneli, `Guid` idempotency anahtarı; denetim olayı.
- KK7 Tenant kapsamı; başkasının kullanıcı-hedefli bildirimi görünmez/okunamaz (404).
## Uçlar
`GET /api/v1/notifications?unreadOnly&beforeAt&beforeId&take` · `GET .../unread-count` · `POST .../{id}/read` · `POST .../read-all` · `POST .../announcements`
