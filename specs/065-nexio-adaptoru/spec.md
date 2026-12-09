# Spec 065: NEXIO adaptörü (`ISlotDataSource` → `SlotMetersReportedV1`)

Modül: Slot (entegrasyon adaptörü) · Ekran: `slot.integration` (map, ingest) · Durum: sunucu uygulandı

## Kabul kriterleri
- KK1 `ISlotDataSource` (Application) kanonik okuma döndürür; NEXIO'ya özgü biçim/kod yalnız `Infrastructure/Integration/NexioDataSource.cs` içindedir. Sözleşme ve simülatör: `docs/slot-kaynak-sozlesmesi.md`.
- KK2 Vendor makine kodu → varlık numarası eşlemesi (`slot.integration:map`); her ekleme/değişiklik denetlenir (eski → yeni). Vendor sayaç kodu → kanonik eşleme sabittir (sürümlü kod).
- KK3 `POST /integration/ingest` (`slot.integration:ingest`): içerik çözümlenir; eşlenmiş makine için `SlotMetersReportedV1` (Source "Nexio", Reference `Nexio:{makine}:{seq}`) outbox'a yazılır. Eşlenmemiş ve geçersiz kayıt atlanır ve raporda sayılır.
- KK4 Idempotency: aynı (kaynak, referans) ikinci kez yayımlanmaz (`source_ingests`, append-only; aynı istek içi tekrar dahil).
- KK5 Özet tek denetim kaydı. Sınır: 4 MiB, 5000 kayıt, geçersiz JSON 400. S Slot makine kaydı gerekmez (S Plus tek başına).
