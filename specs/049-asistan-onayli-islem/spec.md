# Spec 049: Casino asistanı, aşama 2 (onaylı işlem)

Modül: Assistant · Ürün: S Plus'a bağlı isteğe bağlı modül · Durum: Uygulandı (04.12.2026)
Ekranlar: assistant.chat (confirm)

## Amaç
Asistan bir işlemi ÖNERİR; kullanıcı onaylar; işlem ancak o zaman, normal komut yoluyla ve kullanıcının kendi yetkisiyle yürür.

## Kabul kriterleri
- KK1: Öneri yalnız beyaz listedeki işlem türleri için olur (bu sürümde `stay_request.create`). Öneri kaydı: tür, parametreler, öneren, süre (10 dk).
- KK2: Para hareketi (kasa, chip, ödeme, comp ödemesi, puan→nakit) türleri asla öneri olamaz; böyle bir tür kayıt anında reddedilir, kayıt defterine de eklenemez.
- KK3: Öneriyi yalnız onu isteyen kullanıcı onaylar (`assistant.chat:confirm`) ve işlemin kendi yetkisi (ör. `assistant.stay_requests:create`) da gerekir; öneriyi başkası onaylayamaz.
- KK4: Onaydan önce parametreler yeniden doğrulanır; süresi dolmuş, iptal edilmiş veya daha önce onaylanmış öneri çalışmaz (idempotent: aynı öneriyi iki kez onaylamak ikinci kez işlem yapmaz).
- KK5: Öneri, onay, iptal, yürütme her adımda `Actor`, `Terminal`, `ReasonCode`, `CorrelationId` ile denetime düşer ("Asistan aracılığıyla").
- KK6: Araç çıktısı aldıktan sonra aynı turda öneri yapılamaz (Spec 048 KK6).
- KK7: Kullanıcı öneriyi iptal edebilir.
