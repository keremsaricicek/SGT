using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sgt.Modules.FoodBeverage.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialFoodBeverage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "fb");

            migrationBuilder.CreateTable(
                name: "inbox_messages",
                schema: "fb",
                columns: table => new
                {
                    event_id = table.Column<Guid>(type: "uuid", nullable: false),
                    handler = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    processed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_inbox_messages", x => new { x.event_id, x.handler });
                });

            migrationBuilder.CreateTable(
                name: "menu_items",
                schema: "fb",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    category = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    currency = table.Column<string>(type: "char(3)", nullable: false),
                    price = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    tax_rate_percent = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_menu_items", x => new { x.tenant_id, x.id });
                });

            migrationBuilder.CreateTable(
                name: "outbox_messages",
                schema: "fb",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    type = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    payload = table.Column<string>(type: "jsonb", nullable: false),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    next_attempt_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    processed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    attempts = table.Column<int>(type: "integer", nullable: false),
                    last_error = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    dead_lettered = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_outbox_messages", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "outlets",
                schema: "fb",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_outlets", x => new { x.tenant_id, x.id });
                });

            migrationBuilder.CreateTable(
                name: "recipe_lines",
                schema: "fb",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    menu_item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    stock_item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    quantity = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    defined_by = table.Column<Guid>(type: "uuid", nullable: false),
                    defined_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    terminal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    reason_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    correlation_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_recipe_lines", x => new { x.tenant_id, x.menu_item_id, x.version, x.stock_item_id });
                });

            migrationBuilder.CreateTable(
                name: "stock_items",
                schema: "fb",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    unit = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    balance = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    movement_count = table.Column<int>(type: "integer", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_stock_items", x => new { x.tenant_id, x.id });
                });

            migrationBuilder.CreateTable(
                name: "tabs",
                schema: "fb",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    outlet_id = table.Column<Guid>(type: "uuid", nullable: false),
                    place = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    currency = table.Column<string>(type: "char(3)", nullable: false),
                    player_id = table.Column<Guid>(type: "uuid", nullable: true),
                    opened_by = table.Column<Guid>(type: "uuid", nullable: false),
                    opened_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    status = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    closed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    closed_by = table.Column<Guid>(type: "uuid", nullable: true),
                    touch = table.Column<int>(type: "integer", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_tabs", x => new { x.tenant_id, x.id });
                });

            migrationBuilder.CreateTable(
                name: "stock_movements",
                schema: "fb",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    stock_item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    quantity = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    source_id = table.Column<Guid>(type: "uuid", nullable: false),
                    note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    terminal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    reason_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    correlation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_stock_movements", x => new { x.tenant_id, x.id });
                    table.ForeignKey(
                        name: "fk_stock_movements_stock_items_tenant_id_stock_item_id",
                        columns: x => new { x.tenant_id, x.stock_item_id },
                        principalSchema: "fb",
                        principalTable: "stock_items",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "tab_lines",
                schema: "fb",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tab_id = table.Column<Guid>(type: "uuid", nullable: false),
                    menu_item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    quantity = table.Column<int>(type: "integer", nullable: false),
                    unit_price = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    tax_rate_percent = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    reverses_line_id = table.Column<Guid>(type: "uuid", nullable: true),
                    added_by = table.Column<Guid>(type: "uuid", nullable: false),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    terminal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    reason_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    correlation_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_tab_lines", x => new { x.tenant_id, x.id });
                    table.ForeignKey(
                        name: "fk_tab_lines_tabs_tenant_id_tab_id",
                        columns: x => new { x.tenant_id, x.tab_id },
                        principalSchema: "fb",
                        principalTable: "tabs",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "tab_payments",
                schema: "fb",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tab_id = table.Column<Guid>(type: "uuid", nullable: false),
                    method = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    currency = table.Column<string>(type: "char(3)", nullable: false),
                    amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    player_id = table.Column<Guid>(type: "uuid", nullable: true),
                    room_reference = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_tab_payments", x => new { x.tenant_id, x.id });
                    table.ForeignKey(
                        name: "fk_tab_payments_tabs_tenant_id_tab_id",
                        columns: x => new { x.tenant_id, x.tab_id },
                        principalSchema: "fb",
                        principalTable: "tabs",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "void_requests",
                schema: "fb",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tab_id = table.Column<Guid>(type: "uuid", nullable: false),
                    line_id = table.Column<Guid>(type: "uuid", nullable: false),
                    note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    status = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    requested_by = table.Column<Guid>(type: "uuid", nullable: false),
                    requested_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    decided_by = table.Column<Guid>(type: "uuid", nullable: true),
                    decided_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    request_terminal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    request_reason_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    request_correlation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    decision_terminal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    decision_reason_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    decision_correlation_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_void_requests", x => new { x.tenant_id, x.id });
                    table.ForeignKey(
                        name: "fk_void_requests_tabs_tenant_id_tab_id",
                        columns: x => new { x.tenant_id, x.tab_id },
                        principalSchema: "fb",
                        principalTable: "tabs",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_recipe_lines_tenant_id_stock_item_id",
                schema: "fb",
                table: "recipe_lines",
                columns: new[] { "tenant_id", "stock_item_id" });

            migrationBuilder.AddForeignKey(
                name: "fk_recipe_lines_menu_items_tenant_id_menu_item_id",
                schema: "fb",
                table: "recipe_lines",
                columns: new[] { "tenant_id", "menu_item_id" },
                principalSchema: "fb",
                principalTable: "menu_items",
                principalColumns: new[] { "tenant_id", "id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_recipe_lines_stock_items_tenant_id_stock_item_id",
                schema: "fb",
                table: "recipe_lines",
                columns: new[] { "tenant_id", "stock_item_id" },
                principalSchema: "fb",
                principalTable: "stock_items",
                principalColumns: new[] { "tenant_id", "id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.CreateIndex(
                name: "ix_menu_items_tenant_id_category_name",
                schema: "fb",
                table: "menu_items",
                columns: new[] { "tenant_id", "category", "name" });

            migrationBuilder.CreateIndex(
                name: "ix_outbox_messages_next_attempt_at",
                schema: "fb",
                table: "outbox_messages",
                column: "next_attempt_at",
                filter: "processed_at IS NULL AND dead_lettered = false");

            migrationBuilder.CreateIndex(
                name: "ix_outbox_messages_tenant_id_dead_lettered",
                schema: "fb",
                table: "outbox_messages",
                columns: new[] { "tenant_id", "dead_lettered" });

            migrationBuilder.CreateIndex(
                name: "ix_outlets_tenant_id_code",
                schema: "fb",
                table: "outlets",
                columns: new[] { "tenant_id", "code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_stock_movements_tenant_id_stock_item_id_at_id",
                schema: "fb",
                table: "stock_movements",
                columns: new[] { "tenant_id", "stock_item_id", "at", "id" });

            migrationBuilder.CreateIndex(
                name: "ux_stock_movements_sale_once",
                schema: "fb",
                table: "stock_movements",
                columns: new[] { "tenant_id", "source_id", "stock_item_id" },
                unique: true,
                filter: "kind = 'Sale'");

            migrationBuilder.CreateIndex(
                name: "ix_tab_lines_tenant_id_tab_id",
                schema: "fb",
                table: "tab_lines",
                columns: new[] { "tenant_id", "tab_id" });

            migrationBuilder.CreateIndex(
                name: "ux_tab_lines_one_reversal",
                schema: "fb",
                table: "tab_lines",
                columns: new[] { "tenant_id", "reverses_line_id" },
                unique: true,
                filter: "reverses_line_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_tab_payments_tenant_id_player_id",
                schema: "fb",
                table: "tab_payments",
                columns: new[] { "tenant_id", "player_id" },
                filter: "player_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_tab_payments_tenant_id_tab_id",
                schema: "fb",
                table: "tab_payments",
                columns: new[] { "tenant_id", "tab_id" });

            migrationBuilder.CreateIndex(
                name: "ix_tabs_tenant_id_opened_at_id",
                schema: "fb",
                table: "tabs",
                columns: new[] { "tenant_id", "opened_at", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_tabs_tenant_id_status_opened_at",
                schema: "fb",
                table: "tabs",
                columns: new[] { "tenant_id", "status", "opened_at" });

            migrationBuilder.CreateIndex(
                name: "ix_void_requests_tenant_id_tab_id",
                schema: "fb",
                table: "void_requests",
                columns: new[] { "tenant_id", "tab_id" });

            // Kısıtlar ve tetikleyiciler (Spec 031–033): para birimi/tür listeleri, append-only kayıtlar, denge ve bakiye eşitliği.
            migrationBuilder.Sql(@"
ALTER TABLE fb.outlets ADD CONSTRAINT ck_outlets_kind CHECK (kind IN ('CasinoBar','Restaurant'));

ALTER TABLE fb.menu_items
    ADD CONSTRAINT ck_menu_items_price CHECK (price > 0),
    ADD CONSTRAINT ck_menu_items_currency CHECK (currency IN ('TRY','EUR','GBP','USD')),
    ADD CONSTRAINT ck_menu_items_tax CHECK (tax_rate_percent >= 0 AND tax_rate_percent <= 100);

ALTER TABLE fb.tabs
    ADD CONSTRAINT ck_tabs_currency CHECK (currency IN ('TRY','EUR','GBP','USD')),
    ADD CONSTRAINT ck_tabs_status CHECK (status IN ('Open','Closed')),
    ADD CONSTRAINT ck_tabs_closed CHECK ((status = 'Open' AND closed_at IS NULL AND closed_by IS NULL) OR (status = 'Closed' AND closed_at IS NOT NULL AND closed_by IS NOT NULL));

ALTER TABLE fb.tab_lines
    ADD CONSTRAINT ck_tab_lines_quantity CHECK (quantity <> 0 AND quantity BETWEEN -999 AND 999),
    ADD CONSTRAINT ck_tab_lines_price CHECK (unit_price > 0),
    ADD CONSTRAINT ck_tab_lines_tax CHECK (tax_rate_percent >= 0 AND tax_rate_percent <= 100),
    ADD CONSTRAINT ck_tab_lines_reversal CHECK ((reverses_line_id IS NULL) = (quantity > 0));

ALTER TABLE fb.void_requests
    ADD CONSTRAINT ck_void_requests_status CHECK (status IN ('Pending','Approved','Rejected')),
    ADD CONSTRAINT ck_void_requests_decision CHECK (
        (status = 'Pending' AND decided_by IS NULL AND decided_at IS NULL AND decision_terminal IS NULL AND decision_reason_code IS NULL AND decision_correlation_id IS NULL)
        OR (status IN ('Approved','Rejected') AND decided_by IS NOT NULL AND decided_at IS NOT NULL AND decided_by <> requested_by
            AND decision_terminal IS NOT NULL AND decision_reason_code IS NOT NULL AND decision_correlation_id IS NOT NULL));

ALTER TABLE fb.tab_payments
    ADD CONSTRAINT ck_tab_payments_amount CHECK (amount > 0),
    ADD CONSTRAINT ck_tab_payments_currency CHECK (currency IN ('TRY','EUR','GBP','USD')),
    ADD CONSTRAINT ck_tab_payments_method CHECK (method IN ('Cash','Comp','RoomCharge')),
    ADD CONSTRAINT ck_tab_payments_refs CHECK ((method = 'Comp') = (player_id IS NOT NULL) AND (method = 'RoomCharge') = (room_reference IS NOT NULL));

ALTER TABLE fb.stock_movements
    ADD CONSTRAINT ck_stock_movements_kind CHECK (kind IN ('Receipt','Sale','CountAdjustment','Waste')),
    ADD CONSTRAINT ck_stock_movements_sign CHECK (quantity <> 0 AND (kind <> 'Receipt' OR quantity > 0) AND (kind NOT IN ('Sale','Waste') OR quantity < 0));

ALTER TABLE fb.recipe_lines
    ADD CONSTRAINT ck_recipe_lines_quantity CHECK (quantity > 0),
    ADD CONSTRAINT ck_recipe_lines_version CHECK (version >= 1);

ALTER TABLE fb.tab_payments ADD CONSTRAINT ck_tab_payments_room_reference CHECK (room_reference IS NULL OR room_reference ~ '^[A-Za-z0-9][A-Za-z0-9 ./-]{0,19}$');

-- Kalem, ödeme, stok hareketi ve reçete sürümleri append-only: UPDATE/DELETE yasak.
CREATE FUNCTION fb.forbid_change() RETURNS trigger AS $$
BEGIN
    RAISE EXCEPTION '% append-only: % yasak', TG_TABLE_NAME, TG_OP;
END;
$$ LANGUAGE plpgsql;

CREATE TRIGGER tab_lines_append_only BEFORE UPDATE OR DELETE ON fb.tab_lines FOR EACH ROW EXECUTE FUNCTION fb.forbid_change();
CREATE TRIGGER tab_payments_append_only BEFORE UPDATE OR DELETE ON fb.tab_payments FOR EACH ROW EXECUTE FUNCTION fb.forbid_change();
CREATE TRIGGER stock_movements_append_only BEFORE UPDATE OR DELETE ON fb.stock_movements FOR EACH ROW EXECUTE FUNCTION fb.forbid_change();
CREATE TRIGGER recipe_lines_append_only BEFORE UPDATE OR DELETE ON fb.recipe_lines FOR EACH ROW EXECUTE FUNCTION fb.forbid_change();

-- Adisyon silinmez; kapandıktan sonra hiçbir alan değişmez; açıkken kimlik/yer/para birimi/açan değişmez (yer hariç).
CREATE FUNCTION fb.guard_tabs() RETURNS trigger AS $$
BEGIN
    IF TG_OP = 'DELETE' THEN
        RAISE EXCEPTION 'fb.tabs append-only: DELETE yasak';
    END IF;
    IF OLD.status = 'Closed' THEN
        RAISE EXCEPTION 'fb.tabs: kapalı adisyon değiştirilemez';
    END IF;
    IF NEW.tenant_id <> OLD.tenant_id OR NEW.id <> OLD.id OR NEW.outlet_id <> OLD.outlet_id OR NEW.currency <> OLD.currency
       OR NEW.player_id IS DISTINCT FROM OLD.player_id OR NEW.opened_by <> OLD.opened_by OR NEW.opened_at <> OLD.opened_at THEN
        RAISE EXCEPTION 'fb.tabs: değişmez alanlar güncellenemez';
    END IF;
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;
CREATE TRIGGER tabs_guard BEFORE UPDATE OR DELETE ON fb.tabs FOR EACH ROW EXECUTE FUNCTION fb.guard_tabs();

-- İptal isteği silinmez; yalnız Pending'den karar ile çıkar.
CREATE FUNCTION fb.guard_void_requests() RETURNS trigger AS $$
BEGIN
    IF TG_OP = 'DELETE' THEN
        RAISE EXCEPTION 'fb.void_requests append-only: DELETE yasak';
    END IF;
    IF OLD.status <> 'Pending' THEN
        RAISE EXCEPTION 'fb.void_requests: karar verilmiş istek değiştirilemez';
    END IF;
    IF NEW.tenant_id <> OLD.tenant_id OR NEW.id <> OLD.id OR NEW.tab_id <> OLD.tab_id OR NEW.line_id <> OLD.line_id OR NEW.note <> OLD.note
       OR NEW.requested_by <> OLD.requested_by OR NEW.requested_at <> OLD.requested_at OR NEW.request_terminal <> OLD.request_terminal
       OR NEW.request_reason_code <> OLD.request_reason_code OR NEW.request_correlation_id <> OLD.request_correlation_id THEN
        RAISE EXCEPTION 'fb.void_requests: talep alanları değiştirilemez';
    END IF;
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;
CREATE TRIGGER void_requests_guard BEFORE UPDATE OR DELETE ON fb.void_requests FOR EACH ROW EXECUTE FUNCTION fb.guard_void_requests();

-- Denge: kapalı adisyonda ödemeler toplamı = kalemler toplamı (işlem sonunda doğrulanır).
CREATE FUNCTION fb.check_tab_balanced() RETURNS trigger AS $$
DECLARE total numeric; paid numeric;
BEGIN
    IF NEW.status = 'Closed' THEN
        SELECT COALESCE(SUM(quantity * unit_price), 0) INTO total FROM fb.tab_lines WHERE tenant_id = NEW.tenant_id AND tab_id = NEW.id;
        SELECT COALESCE(SUM(amount), 0) INTO paid FROM fb.tab_payments WHERE tenant_id = NEW.tenant_id AND tab_id = NEW.id;
        IF total <> paid THEN
            RAISE EXCEPTION 'fb.tabs: ödemeler toplamı (%) adisyon toplamına (%) eşit değil', paid, total;
        END IF;
    END IF;
    RETURN NULL;
END;
$$ LANGUAGE plpgsql;
CREATE CONSTRAINT TRIGGER tabs_balanced AFTER INSERT OR UPDATE ON fb.tabs DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION fb.check_tab_balanced();

-- Bakiye: stok önbelleği = hareketler toplamı (işlem sonunda doğrulanır).
CREATE FUNCTION fb.check_stock_balance() RETURNS trigger AS $$
DECLARE total numeric;
BEGIN
    SELECT COALESCE(SUM(quantity), 0) INTO total FROM fb.stock_movements WHERE tenant_id = NEW.tenant_id AND stock_item_id = NEW.id;
    IF total <> NEW.balance THEN
        RAISE EXCEPTION 'fb.stock_items: bakiye (%) hareket toplamına (%) eşit değil', NEW.balance, total;
    END IF;
    RETURN NULL;
END;
$$ LANGUAGE plpgsql;
CREATE CONSTRAINT TRIGGER stock_items_balanced AFTER INSERT OR UPDATE ON fb.stock_items DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION fb.check_stock_balance();

-- Kapalı adisyona kalem/ödeme eklenemez: işlem sonunda kapalı adisyon yine dengede olmalı (kalem ve ödeme eklemek dengeyi bozar).
-- Fiyatlar KDV dahil (brüt) tutardır; bu yüzden denge brüt toplamla yapılır, KDV ayrıca denge gerektirmez.
CREATE FUNCTION fb.check_tab_child_balanced() RETURNS trigger AS $$
DECLARE tab_status text; total numeric; paid numeric;
BEGIN
    SELECT status INTO tab_status FROM fb.tabs WHERE tenant_id = NEW.tenant_id AND id = NEW.tab_id;
    IF tab_status = 'Closed' THEN
        SELECT COALESCE(SUM(quantity * unit_price), 0) INTO total FROM fb.tab_lines WHERE tenant_id = NEW.tenant_id AND tab_id = NEW.tab_id;
        SELECT COALESCE(SUM(amount), 0) INTO paid FROM fb.tab_payments WHERE tenant_id = NEW.tenant_id AND tab_id = NEW.tab_id;
        IF total <> paid THEN
            RAISE EXCEPTION 'fb: kapalı adisyona kalem/ödeme eklenemez (ödemeler %, kalemler %)', paid, total;
        END IF;
    END IF;
    RETURN NULL;
END;
$$ LANGUAGE plpgsql;
CREATE CONSTRAINT TRIGGER tab_lines_closed_check AFTER INSERT ON fb.tab_lines DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION fb.check_tab_child_balanced();
CREATE CONSTRAINT TRIGGER tab_payments_closed_check AFTER INSERT ON fb.tab_payments DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION fb.check_tab_child_balanced();

-- Ters kalem: aynı adisyonda, ters olmayan orijinalin tam eksi miktarı, aynı ürün ve fiyat.
CREATE FUNCTION fb.check_line_reversal() RETURNS trigger AS $$
DECLARE orig fb.tab_lines%ROWTYPE;
BEGIN
    IF NEW.reverses_line_id IS NOT NULL THEN
        SELECT * INTO orig FROM fb.tab_lines WHERE tenant_id = NEW.tenant_id AND id = NEW.reverses_line_id;
        IF NOT FOUND OR orig.tab_id <> NEW.tab_id OR orig.reverses_line_id IS NOT NULL OR orig.quantity <> -NEW.quantity
           OR orig.menu_item_id <> NEW.menu_item_id OR orig.unit_price <> NEW.unit_price THEN
            RAISE EXCEPTION 'fb.tab_lines: ters kalem orijinalin aynı adisyonda, tam eksi miktarı olmalıdır';
        END IF;
    END IF;
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;
CREATE TRIGGER tab_lines_reversal_check BEFORE INSERT ON fb.tab_lines FOR EACH ROW EXECUTE FUNCTION fb.check_line_reversal();");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
DROP TRIGGER IF EXISTS tab_lines_reversal_check ON fb.tab_lines;
DROP FUNCTION IF EXISTS fb.check_line_reversal();
DROP TRIGGER IF EXISTS tab_payments_closed_check ON fb.tab_payments;
DROP TRIGGER IF EXISTS tab_lines_closed_check ON fb.tab_lines;
DROP FUNCTION IF EXISTS fb.check_tab_child_balanced();
DROP TRIGGER IF EXISTS recipe_lines_append_only ON fb.recipe_lines;
DROP TRIGGER IF EXISTS stock_items_balanced ON fb.stock_items;
DROP FUNCTION IF EXISTS fb.check_stock_balance();
DROP TRIGGER IF EXISTS tabs_balanced ON fb.tabs;
DROP FUNCTION IF EXISTS fb.check_tab_balanced();
DROP TRIGGER IF EXISTS void_requests_guard ON fb.void_requests;
DROP FUNCTION IF EXISTS fb.guard_void_requests();
DROP TRIGGER IF EXISTS tabs_guard ON fb.tabs;
DROP FUNCTION IF EXISTS fb.guard_tabs();
DROP TRIGGER IF EXISTS stock_movements_append_only ON fb.stock_movements;
DROP TRIGGER IF EXISTS tab_payments_append_only ON fb.tab_payments;
DROP TRIGGER IF EXISTS tab_lines_append_only ON fb.tab_lines;
DROP FUNCTION IF EXISTS fb.forbid_change();");

            migrationBuilder.DropTable(
                name: "recipe_lines",
                schema: "fb");

            migrationBuilder.DropTable(
                name: "inbox_messages",
                schema: "fb");

            migrationBuilder.DropTable(
                name: "menu_items",
                schema: "fb");

            migrationBuilder.DropTable(
                name: "outbox_messages",
                schema: "fb");

            migrationBuilder.DropTable(
                name: "outlets",
                schema: "fb");

            migrationBuilder.DropTable(
                name: "stock_movements",
                schema: "fb");

            migrationBuilder.DropTable(
                name: "tab_lines",
                schema: "fb");

            migrationBuilder.DropTable(
                name: "tab_payments",
                schema: "fb");

            migrationBuilder.DropTable(
                name: "void_requests",
                schema: "fb");

            migrationBuilder.DropTable(
                name: "stock_items",
                schema: "fb");

            migrationBuilder.DropTable(
                name: "tabs",
                schema: "fb");
        }
    }
}
