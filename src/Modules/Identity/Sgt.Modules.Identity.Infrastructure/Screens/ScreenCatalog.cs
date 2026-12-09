using Sgt.Modules.Identity.Application.Ports;
using Sgt.Modules.Identity.Domain;

namespace Sgt.Modules.Identity.Infrastructure.Screens;

/// <summary>
/// Ekran kataloğu (docs/s-plus-ekranlar.md). Yeni ekran = bu listeye bir satır.
/// Kod biçimi: &lt;alan&gt;.&lt;ekran&gt;; alanlar rol şablonlarında kullanılır.
/// </summary>
internal sealed class ScreenCatalog : IScreenCatalog
{
    public IReadOnlyList<ScreenDefinition> All { get; } =
    [
        // Çekirdek / Yönetim
        new("admin.users", Product.Core, ["create", "deactivate"]),
        new("admin.roles", Product.Core, ["operate"]),
        new("admin.permission_history", Product.Core, []),
        new("admin.audit", Product.Core, []),
        new("admin.settings", Product.Core, ["exchange_rate"]),
        new("admin.notifications", Product.Core, ["publish"]),
        new("admin.licenses", Product.Core, []),
        new("admin.integrations", Product.Core, ["reprocess"]),
        new("admin.code_lists", Product.Core, ["define", "edit", "deactivate"]),
        new("approvals.inbox", Product.Core, []),
        new("surveillance.incidents", Product.SPlus, ["open", "note", "close", "approve_close"]),

        // Oyuncu
        new("player.search", Product.SPlus, []),
        new("player.locator", Product.SPlus, []),
        new("player.profile", Product.SPlus, ["create", "edit", "issue_card", "cancel_card"]),
        new("player.history", Product.SPlus, []),
        new("player.restrictions", Product.SPlus, ["add", "remove"]),
        new("player.host", Product.SPlus, ["assign"]),
        new("player.entry", Product.SPlus, ["check", "configure"]),
        new("player.preferences", Product.SPlus, ["edit"]),
        new("player.birthdays", Product.SPlus, ["publish"]),
        new("player.documents", Product.SPlus, ["upload", "download", "archive"]),

        // Canlı oyun
        new("live.tables", Product.SPlus, ["define", "edit", "deactivate"]),
        new("live.table_session", Product.SPlus, ["open", "close"]),
        new("live.rating", Product.SPlus, ["start", "finish", "correct"]),
        new("live.dealer_rotation", Product.SPlus, ["assign", "end"]),
        new("live.hands", Product.SPlus, ["record"]),
        new("live.chip_tracking", Product.SPlus, []),
        new("live.devices", Product.SPlus, ["register", "rotate", "revoke"]),
        new("live.chips", Product.SPlus, ["request", "approve"]),
        new("live.drop", Product.SPlus, ["session", "enter", "approve", "correct"]),

        // Slot (ekranlar S Plus'ındır; veri kaynağı NEXIO veya S Slot)
        new("slot.floor", Product.SPlus, []),
        new("slot.machine", Product.SPlus, []),
        new("slot.jackpot", Product.SPlus, ["record", "approve"]),
        new("slot.progressive", Product.SPlus, ["define", "contribute", "request_hit", "approve_hit"]),
        new("slot.manual_entry", Product.SPlus, ["enter", "import"]),
        new("slot.machines_setup", Product.SPlus, ["define"]),
        new("slot.sessions", Product.SPlus, ["card_in", "card_out"]),
        new("slot.tito", Product.SPlus, ["issue_manual", "machine_redeem", "void", "void_approve", "expire"]),
        new("slot.integration", Product.SPlus, ["map", "ingest"]),

        // S Slot (Spec 051; lisans anahtarı S Slot, S Plus gerekmez). Alan "slot" olduğundan slot müdürü şablonu bunları kapsar.
        new("slot.inventory", Product.SSlot, ["define", "request_correction", "approve_correction"]),
        new("slot.meters", Product.SSlot, ["enter", "ingest", "import", "adjust"]),
        new("slot.performance", Product.SSlot, []),
        new("slot.maintenance", Product.SSlot, ["open", "close"]),
        new("slot.alerts", Product.SSlot, ["acknowledge"]),
        new("slot.drop_count", Product.SSlot, ["count", "request_reversal", "approve_reversal"]),

        // Kasa
        new("cage.shift", Product.SPlus, ["open", "close", "count", "print"]),
        new("cage.cash", Product.SPlus, ["cash_in", "cash_out"]),
        new("cage.chips", Product.SPlus, ["sell", "redeem"]),
        new("cage.exchange", Product.SPlus, ["exchange"]),
        new("cage.adjustment", Product.SPlus, ["request", "approve"]),
        new("cage.summary", Product.SPlus, []),
        new("cage.receipt", Product.SPlus, ["print"]),
        new("cage.comp_payout", Product.SPlus, ["pay", "approve"]),
        new("cage.fb_cash", Product.SPlus, ["apply"]),
        new("cage.staff_payouts", Product.SPlus, ["apply"]),
        new("cage.handpay", Product.SPlus, ["pay"]),
        new("cage.tito", Product.SPlus, ["redeem", "approve"]),
        new("cage.hotel_cash", Product.SPlus, ["apply"]),
        new("cage.promo_cash", Product.SPlus, ["apply"]),
        new("settings.finance", Product.SPlus, ["propose", "approve"]),
        new("vault.stock", Product.SPlus, []),
        new("vault.external", Product.SPlus, ["request", "approve"]),
        new("vault.transfer", Product.SPlus, ["request", "approve"]),
        new("vault.count", Product.SPlus, ["request", "approve"]),

        // Oyuncu hesabı (Spec 017)
        new("account.player", Product.SPlus, []),
        new("account.buyin", Product.SPlus, ["record"]),
        new("account.plaque", Product.SPlus, ["exchange"]),
        new("account.hand", Product.SPlus, ["record"]),
        new("account.cashout", Product.SPlus, ["execute"]),
        new("account.discount", Product.SPlus, ["request", "approve"]),
        new("account.reconciliation", Product.SPlus, []),
        new("account.handrejects", Product.SPlus, ["reapply"]),
        new("account.chipadjust", Product.SPlus, ["approve"]),

        // Marker ve kripto (Spec 018)
        new("marker.issue", Product.SPlus, ["request", "approve"]),
        new("marker.repayment", Product.SPlus, ["record"]),
        new("marker.follow", Product.SPlus, []),
        new("crypto.purchase", Product.SPlus, ["request", "approve"]),

        // Loyalty / Host
        new("loyalty.points", Product.SPlus, ["adjust", "approve"]),
        new("loyalty.comp", Product.SPlus, ["request", "approve", "give", "policy_propose", "policy_approve"]),
        new("loyalty.host_portfolio", Product.SPlus, []),
        new("loyalty.promotions", Product.SPlus, ["define", "issue", "redeem", "void", "approve"]),
        new("loyalty.tournaments", Product.SPlus, ["define", "register", "withdraw", "score", "approve_prizes"]),
        new("loyalty.rules", Product.SPlus, ["propose", "approve", "run_expiry"]),

        // F&B (Spec 031-033; lisans anahtarı S Plus)
        new("fb.outlets", Product.SPlus, ["define"]),
        new("fb.menu", Product.SPlus, ["define"]),
        new("fb.tabs", Product.SPlus, ["open", "add_line", "assign", "close", "void_request", "void_approve", "correct_payment", "approve_payment_correction"]),
        new("fb.stock", Product.SPlus, ["receive", "count", "waste"]),
        new("fb.recipes", Product.SPlus, ["define"]),

        // Muhasebe (Spec 034-036; lisans anahtarı S Plus)
        new("accounting.chart", Product.SPlus, ["define"]),
        new("accounting.journal", Product.SPlus, ["post"]),
        new("accounting.reversal", Product.SPlus, ["request", "approve"]),
        new("accounting.mapping", Product.SPlus, ["propose", "approve"]),
        new("accounting.suspense", Product.SPlus, ["reprocess"]),
        new("accounting.period", Product.SPlus, ["close", "reopen", "reopen_approve"]),
        new("accounting.trial_balance", Product.SPlus, []),
        new("accounting.balance_sheet", Product.SPlus, []),
        new("accounting.income_statement", Product.SPlus, []),

        // İK (Spec 037-040; lisans anahtarı S Plus)
        new("hr.employees", Product.SPlus, ["create", "edit", "terminate", "link_player", "assign_card", "anonymize_request", "anonymize_approve"]),
        new("hr.contracts", Product.SPlus, ["define"]),
        new("hr.documents", Product.SPlus, ["upload", "download", "archive"]),
        new("hr.credentials", Product.SPlus, ["record"]),
        new("hr.credential_alerts", Product.SPlus, ["run"]),
        new("hr.shifts", Product.SPlus, ["plan"]),
        new("hr.attendance", Product.SPlus, ["clock", "correct"]),
        new("hr.leave", Product.SPlus, ["request", "approve"]),
        new("hr.overtime", Product.SPlus, ["request", "approve"]),
        new("hr.payroll_rates", Product.SPlus, ["propose", "approve"]),
        new("hr.payroll", Product.SPlus, ["create", "approve", "pay"]),
        new("hr.advances", Product.SPlus, ["request", "approve"]),
        new("hr.deductions", Product.SPlus, ["request", "approve"]),
        new("hr.tronc", Product.SPlus, ["create", "approve"]),
        new("hr.payroll_cancellations", Product.SPlus, ["request", "approve"]),
        new("hr.background_checks", Product.SPlus, ["record"]),
        new("hr.gaming_ban", Product.SPlus, ["add", "remove"]),
        new("hr.blacklist", Product.SPlus, ["add", "remove"]),
        new("hr.performance", Product.SPlus, ["record"]),
        new("hr.discipline", Product.SPlus, ["record"]),
        new("hr.recruitment", Product.SPlus, ["manage", "hire"]),

        // Casino asistanı (Spec 048-050; lisans: Assistant, S Plus'a bağlı)
        new("assistant.chat", Product.Assistant, ["confirm", "delete"]),
        new("assistant.stay_requests", Product.Assistant, ["create", "approve"]),
        new("assistant.work_items", Product.Assistant, ["complete"]),
        new("assistant.history", Product.Assistant, ["purge", "destroy"]),

        // Otel / S Vista (Spec 041-044; lisans anahtarı S Vista, S Plus gerekmez)
        new("hotel.room_types", Product.SVista, ["define", "edit", "deactivate"]),
        new("hotel.rooms", Product.SVista, ["define", "edit", "deactivate"]),
        new("hotel.guests", Product.SVista, ["create", "update_profile", "view_profile", "anonymize_request", "anonymize_approve"]),
        new("hotel.reservations", Product.SVista, ["create", "approve", "cancel", "assign_guest", "request", "modify", "guarantee"]),
        new("hotel.frontdesk", Product.SVista, ["check_in", "check_out", "no_show", "walk_in", "move_room", "departure_fee"]),
        new("hotel.folios", Product.SVista, ["post", "post_nights", "reverse_request", "reverse_approve", "assign_unmatched", "reject_unmatched", "split", "transfer"]),
        new("hotel.payments", Product.SVista, ["take"]),
        new("hotel.settings", Product.SVista, ["propose", "approve"]),
        new("hotel.casino", Product.SVista, ["link"]),
        new("hotel.housekeeping", Product.SVista, ["update", "inspect", "assign"]),
        new("hotel.keys", Product.SVista, ["issue", "cancel"]),
        new("hotel.groups", Product.SVista, ["define", "pickup", "transfer", "pay", "close"]),
        new("hotel.packages", Product.SVista, ["define", "deactivate"]),
        new("hotel.maintenance", Product.SVista, ["create", "update"]),
        new("hotel.services", Product.SVista, ["define", "book", "complete"]),
        new("hotel.rate_plans", Product.SVista, ["define", "season", "deactivate"]),
        new("hotel.night_audit", Product.SVista, ["run", "configure"]),
        new("hotel.invoices", Product.SVista, ["issue"]),
        new("hotel.city_ledger", Product.SVista, ["define", "transfer", "settle"]),

        // Raporlar
        new("report.daily", Product.SPlus, []),
        new("report.live_floor", Product.SPlus, []),
        new("report.targets", Product.SPlus, ["propose", "approve"]),
        new("report.live", Product.SPlus, []),
        new("report.hotel", Product.SVista, []),
        new("report.slot", Product.SPlus, []),
        new("report.cage", Product.SPlus, []),
        new("report.player", Product.SPlus, []),
        new("report.official", Product.SPlus, []),
        new("report.official_settings", Product.SPlus, ["propose", "approve"]),
        new("report.host", Product.SPlus, []),
        new("report.reconciliation", Product.SPlus, []),
        new("report.fnb", Product.SPlus, []),
        new("report.accounting", Product.SPlus, []),
        new("report.hr", Product.SPlus, []),
        new("report.export", Product.SPlus, ["run"]),
    ];
}
