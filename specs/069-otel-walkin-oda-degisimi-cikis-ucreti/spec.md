# Spec 069: Walk-in, oda değişimi, upgrade, erken/geç çıkış

Modül: Hotel (#12)

## Kabul kriterleri
- KK1: Walk-in: bugün giriş, oda seçilir; rezervasyon (Onaylı) ve giriş tek işlemde. Oda temiz ve boş olmalı, misafir zorunlu, 1-60 gece. İdempotent.
- KK2: Oda değişimi: girişli konaklama, aynı tipte başka temiz/boş oda; eski oda Dirty. Aynı hedefe tekrar istek etkisiz.
- KK3: Upgrade: farklı tipe geçiş; fatura tipi rezervasyondaki kalır. Ücret farkı > 0 ise folioya "Diğer" masrafı (anahtar zorunlu, bir kez).
- KK4: Erken (çıkış gününden önce) / geç (çıkış günü ve sonrası) çıkış ücreti folioya "Diğer" masrafı; tesis varsayılan vergisi; idempotent. Erken çıkışta kullanılmayan geceler çıkışta zaten yazılmaz.
- İzinler: `hotel.frontdesk:walk_in`, `move_room`, `departure_fee`.
