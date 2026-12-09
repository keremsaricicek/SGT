# Spec 080: Onay kutusu, kalan modüller

Modül: BuildingBlocks + Hotel, Accounting, HumanResources, Loyalty, Audit · Spec 071'in devamı

## Kabul kriterleri
- KK1 Hotel (folio düzeltmesi, vergi önerisi, misafir anonimleştirme, rezervasyon onayı), Accounting (ters kayıt, eşleme önerisi, dönem açma), HumanResources (izin, mesai, oranlar, avans, kesinti, tronc, bordro kalemi iptali, bordro, personel anonimleştirme), Loyalty (puan düzeltme, comp, kural/politika önerisi, doğrudan comp, promosyon, kupon, turnuva bitişi), Audit (olay kapatma) bekleyen talepleri ortak kutuda listelenir.
- KK2 Karar yolu üst kayıt kimliği gerektiriyorsa (folio, misafir, personel) `ExtraColumn` ile `{extra}` yer tutucusuna yazılır.
- KK3 GamingFloor'da dört göz gerektiren talep türü yoktur; kaynak eklenmez.
- KK4 Filtre ve imleç SQL'de; her kaynağın SQL'i gerçek PostgreSQL'de çalışır (`unavailableModules` boş).
