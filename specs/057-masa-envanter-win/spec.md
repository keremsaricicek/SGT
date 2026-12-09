# Spec 057: Masa açılış/kapanış envanteri ve masa win

Modül: GamingFloor (+ Finance sözleşmesi `ITableFlowQuery`) · Ekran: `live.table_session` · Yapım listesi #3

## Kabul kriterleri
- KK1: Açılış stoğu (Spec 028) ve kapanış envanteri (≥ 0, 2 haneli, masa para biriminde, isteğe bağlı) masa oturumuyla saklanır ve denetime yazılır.
- KK2: Win = kapanış + credit + drop − açılış − fill. Kapanış girilmediyse win hesaplanmaz (null).
- KK3: Fill/credit oturum süresinde onaylananlardır; drop oturumun kapandığı iş gününün net (düzeltmeli) onaylı drop'udur ve aynı masanın o gün son oturumuna yazılır.
- KK4: `GET /api/v1/floor/table-win?from&to` en çok 31 gün / 200 oturum; kiracı kapsamlı.
