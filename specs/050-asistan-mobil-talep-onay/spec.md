# Spec 050: Casino asistanı, aşama 3 (mobil talep-onay akışı, sesli komut portu)

Modül: Assistant · Ürün: S Plus'a bağlı isteğe bağlı modül · Durum: Uygulandı (04.12.2026)
Ekranlar: assistant.stay_requests, assistant.work_items

## Amaç
Mobilden talep ve onay: marketing bir oyuncu için konaklama talep eder, müdür onaylar, onaylanınca PR iş listesine düşer.
Hotel modülü henüz yoktur: onay `StayRequestApprovedV1` Contracts olayıyla yayımlanır (Hotel sonra tüketir).

## Kabul kriterleri
- KK1: `assistant.stay_requests:create` yetkilisi konaklama talebi açar: oyuncu, giriş/çıkış tarihi (çıkış > giriş, en çok 30 gece, geçmiş değil), kişi sayısı 1–10,
  serbest not (en çok 500; kişisel/sağlık verisi yazılmaz uyarısı). İstemci `RequestId` ile idempotent; aynı anahtar farklı içerikle `DuplicateRequestMismatch`.
- KK2: Kısıtlı oyuncu (IPlayerStatusQuery: Yasaklı/Kendini dışlama) için talep ve onay engellenir; talepte ve onayda yeniden okunur.
- KK3: `assistant.stay_requests:approve` yetkilisi onaylar/reddeder; talebi açan onaylayamaz (dört göz). Talep açık (Pending) olmalıdır.
- KK4: Onaylanınca aynı işlemde PR iş listesine bir iş düşer ve `StayRequestApprovedV1` outbox'a yazılır (denetime de düşer);
  talep/ret/onay her adımda Actor, Terminal, ReasonCode, CorrelationId taşır.
- KK5: `assistant.work_items:view` yetkilisi iş listesini sayfalı görür; `assistant.work_items:complete` işi tamamlar (tek seferlik).
- KK6: Onay sonrası talebin alanları (oyuncu, tarih, kişi) değişmez (DB tetikleyicisi).
- KK7: Sesli komut `IVoiceTranscriber` portudur; adaptör yoktur. Kayıtlı değilse `Assistant.VoiceUnavailable`; varsa çevrilen metin normal mesaj akışına girer.
- KK8: Talep listesi imleçli/sayfalıdır, filtre SQL'dedir.

## Kapsam dışı
Hotel modülü, push bildirimi gönderimi, gerçek ses adaptörü, oda/fiyat.
