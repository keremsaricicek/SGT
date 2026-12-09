# Spec 071: Ortak onay kutusu

Durum: uygulandı (Finance + Slot kaynakları). Kapsam: ozellik-kapsami #24.

## Amaç
Onaylayıcı, tüm modüllerdeki bekleyen dört göz taleplerini tek listede görür; kararı her talebin kendi modül ucuna verir (kutu karar vermez).

## Kurallar
- K1 `GET /api/v1/approvals/pending?module=&limit=&cursor=` (izin `approvals.inbox:view`). Sayfalama imleci (RequestedAt, Id) artan; limit en çok 100.
- K2 Her modül `IPendingApprovalSource` (BuildingBlocks) uygular ve yalnız kendi tablosunu okur; tenant süzgeci SQL'de. Başka modülün içine girilmez.
- K3 Satır yalnızca çağıranın karar iznine (`approvePermission`) sahip olduğu türlerde görünür; `canDecide` = talebi kendisi açmamış (dört göz). Karar için `decisionPath` ucuna `{ approve, reasonCode }` POST edilir.
- K4 Bir modülün kaynağı hata verirse diğerleri döner; `unavailableModules` eksik modülü bildirir.
- K5 Satır kişisel veri taşımaz (özet = tür + etiket + tutar).

## Kaynaklar
Finance: kasa düzeltme, kripto alım, marker, tesis ayarı, iskonto, chip düzeltme, ana kasa dış/transfer/sayım, masa fill/credit, masa drop.
Slot: el ödemesi, drop sayım ters kaydı, durum düzeltmesi, TITO bozdurma (eşik üstü), TITO iptal.
Diğer modüller (Accounting, HR, Loyalty...) tek dosyada `SqlPendingApprovalSource` tablo listesi eklenerek bağlanır (kendi sahibi yapar).

## Kabul
- Gerçek PostgreSQL'de tüm kaynak sorguları çalışır (`ApprovalInboxApiTests`); izinsiz kullanıcı 403, karar izni olmayan satırı görmez, geçersiz imleç 400.
