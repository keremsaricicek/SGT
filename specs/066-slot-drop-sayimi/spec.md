# Spec 066: Slot drop sayımı ve sayaç mutabakatı

Modül: Slot · Ekran: `slot.drop_count` (count, request_reversal, approve_reversal) · Durum: sunucu uygulandı

## Kabul kriterleri
- KK1 Sayım (`slot.drop_count:count`): makine + sayılan nakit (≥ 0, 2 ondalık, makine para birimi); `countId` idempotency. Makinenin en az bir sayaç okuması olmalı.
- KK2 Fark = sayılan − (sayaç drop − önceki geçerli sayımın sayaç drop'u). İlk sayım tabanı kurar (fark yok).
- KK3 Eşik üstü (|fark| > max(5,00; sayaç farkının %0,5'i)) uyarı (`DropVariance`, makine başına tek açık) ve olayda işaret. Eşik güvenli varsayılandır (tesis ayarı sonraki iş).
- KK4 Düzeltme yalnız ters kayıt isteğiyle: sayım başına tek (reddedilmemiş) istek, dört göz (isteyen ≠ onaylayan). Onayda `SlotDropCountedV1` negatif tutar + `Reverses`; sonraki farklarda o sayım taban olmaz.
- KK5 DB: sayımlar append-only; ters kayıt silinemez, yalnız Pending'den karara geçer; FK ve kısmi UNIQUE.
- KK6 Olay `SlotDropCountedV1` (AuditContext) Finance'e hazır; kasa/ana kasa kaydı kapsam dışı.
