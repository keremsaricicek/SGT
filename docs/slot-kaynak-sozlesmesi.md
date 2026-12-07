# Slot veri kaynağı sözleşmesi ve NEXIO simülatörü

Tek giriş: `SlotMetersReportedV1` (Source "Nexio" | "SSlot" | manuel). Kaynak protokolü yalnız adaptörde.

## NEXIO dışa aktarma biçimi (sözleşme varsayımı)
`POST /api/v1/slot/integration/ingest` gövdesi: `{ "source": "Nexio", "content": "<JSON metni>", "reasonCode": "INGEST" }`. İçerik:
```json
{"readings":[{"machine":"NX-17","seq":"1042","at":"2026-12-06T10:00:00Z","reset":false,
  "meters":{"TOTAL_IN":1000.5,"TOTAL_OUT":900,"JACKPOT":0,"GAMES":120}}]}
```
- Sayaç kodu eşlemesi: TOTAL_IN→CoinIn, TOTAL_OUT→CoinOut, JACKPOT→Jackpot, GAMES→GamesPlayed. Dördü de zorunlu, negatif olamaz, tutar en çok 2 ondalık, GAMES tamsayı.
- `machine` önce `POST /integration/vendor-mappings` ile varlık numarasına eşlenir (denetlenir). Eşlenmemiş makine atlanır (raporda "unmapped").
- Referans `Nexio:{machine}:{seq}`; aynı referans bir daha yayımlanmaz. Sınır 4 MiB / 5000 kayıt.
- Gerçek NEXIO API'si (dosya/REST/DB) bağlanınca yalnız `NexioFeedParser` ve yeni bir `ISlotDataSource` gerçeklemesi değişir; handler, olay ve ekranlar değişmez.
## Simülatör
Test ve demo için yukarıdaki JSON elle veya betikle üretilip ingest ucuna gönderilir (`tests/Api/Sgt.Api.Tests/SlotOpsApiTests.cs` örneği). Sahte kaynak: testlerde `FakeSource : ISlotDataSource`.
