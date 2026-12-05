using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sgt.Modules.HumanResources.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialStaff : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "hr");

            migrationBuilder.CreateTable(
                name: "employee_counters",
                schema: "hr",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    last_number = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_employee_counters", x => x.tenant_id);
                });

            migrationBuilder.CreateTable(
                name: "employees",
                schema: "hr",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    sequence = table.Column<long>(type: "bigint", nullable: false),
                    number = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    first_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    last_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    birth_date = table.Column<DateOnly>(type: "date", nullable: false),
                    nationality = table.Column<string>(type: "char(2)", nullable: false),
                    document_type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    document_blind_index = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    document_encrypted = table.Column<string>(type: "text", nullable: false),
                    phone_encrypted = table.Column<string>(type: "text", nullable: true),
                    status = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    hire_date = table.Column<DateOnly>(type: "date", nullable: false),
                    termination_date = table.Column<DateOnly>(type: "date", nullable: true),
                    linked_player_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    terminal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    reason_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    correlation_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_employees", x => new { x.tenant_id, x.id });
                });

            migrationBuilder.CreateTable(
                name: "inbox_messages",
                schema: "hr",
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
                name: "outbox_messages",
                schema: "hr",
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
                name: "contracts",
                schema: "hr",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    employee_id = table.Column<Guid>(type: "uuid", nullable: false),
                    position = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    department = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    kind = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    start_date = table.Column<DateOnly>(type: "date", nullable: false),
                    end_date = table.Column<DateOnly>(type: "date", nullable: true),
                    currency = table.Column<string>(type: "char(3)", nullable: false),
                    monthly_gross = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    terminal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    reason_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    correlation_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_contracts", x => new { x.tenant_id, x.id });
                    table.ForeignKey(
                        name: "fk_contracts_employees_tenant_id_employee_id",
                        columns: x => new { x.tenant_id, x.employee_id },
                        principalSchema: "hr",
                        principalTable: "employees",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "credentials",
                schema: "hr",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    employee_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    label = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    issued_on = table.Column<DateOnly>(type: "date", nullable: true),
                    expires_on = table.Column<DateOnly>(type: "date", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    terminal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    reason_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    correlation_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_credentials", x => new { x.tenant_id, x.id });
                    table.ForeignKey(
                        name: "fk_credentials_employees_tenant_id_employee_id",
                        columns: x => new { x.tenant_id, x.employee_id },
                        principalSchema: "hr",
                        principalTable: "employees",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "employee_documents",
                schema: "hr",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    employee_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    file_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    content_type = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    size_bytes = table.Column<long>(type: "bigint", nullable: false),
                    sha256 = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    storage_key = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    is_archived = table.Column<bool>(type: "boolean", nullable: false),
                    uploaded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    terminal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    reason_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    correlation_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_employee_documents", x => new { x.tenant_id, x.id });
                    table.ForeignKey(
                        name: "fk_employee_documents_employees_tenant_id_employee_id",
                        columns: x => new { x.tenant_id, x.employee_id },
                        principalSchema: "hr",
                        principalTable: "employees",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "credential_warnings",
                schema: "hr",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    credential_id = table.Column<Guid>(type: "uuid", nullable: false),
                    threshold_days = table.Column<int>(type: "integer", nullable: false),
                    event_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sent_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_credential_warnings", x => new { x.tenant_id, x.credential_id, x.threshold_days });
                    table.ForeignKey(
                        name: "fk_credential_warnings_credentials_tenant_id_credential_id",
                        columns: x => new { x.tenant_id, x.credential_id },
                        principalSchema: "hr",
                        principalTable: "credentials",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_contracts_tenant_id_employee_id_start_date",
                schema: "hr",
                table: "contracts",
                columns: new[] { "tenant_id", "employee_id", "start_date" });

            migrationBuilder.CreateIndex(
                name: "ix_credentials_tenant_id_employee_id_kind_expires_on",
                schema: "hr",
                table: "credentials",
                columns: new[] { "tenant_id", "employee_id", "kind", "expires_on" });

            migrationBuilder.CreateIndex(
                name: "ix_credentials_tenant_id_expires_on_id",
                schema: "hr",
                table: "credentials",
                columns: new[] { "tenant_id", "expires_on", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_employee_documents_tenant_id_employee_id_uploaded_at",
                schema: "hr",
                table: "employee_documents",
                columns: new[] { "tenant_id", "employee_id", "uploaded_at" });

            migrationBuilder.CreateIndex(
                name: "ix_employees_tenant_id_last_name_first_name",
                schema: "hr",
                table: "employees",
                columns: new[] { "tenant_id", "last_name", "first_name" });

            migrationBuilder.CreateIndex(
                name: "ix_employees_tenant_id_sequence",
                schema: "hr",
                table: "employees",
                columns: new[] { "tenant_id", "sequence" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_employees_document",
                schema: "hr",
                table: "employees",
                columns: new[] { "tenant_id", "document_type", "document_blind_index" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_employees_linked_player",
                schema: "hr",
                table: "employees",
                columns: new[] { "tenant_id", "linked_player_id" },
                unique: true,
                filter: "linked_player_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_outbox_messages_next_attempt_at",
                schema: "hr",
                table: "outbox_messages",
                column: "next_attempt_at",
                filter: "processed_at IS NULL AND dead_lettered = false");

            migrationBuilder.CreateIndex(
                name: "ix_outbox_messages_tenant_id_dead_lettered",
                schema: "hr",
                table: "outbox_messages",
                columns: new[] { "tenant_id", "dead_lettered" });

            // Kısıtlar ve tetikleyiciler (Spec 037): CHECK listeleri, append-only kayıtlar, personel/belge değişim koruması.
            migrationBuilder.Sql(@"
ALTER TABLE hr.employees
    ADD CONSTRAINT ck_employees_status CHECK (status IN ('Active','Terminated')),
    ADD CONSTRAINT ck_employees_doc_type CHECK (document_type IN ('NationalId','Passport','ResidencePermit')),
    ADD CONSTRAINT ck_employees_termination CHECK ((status = 'Terminated') = (termination_date IS NOT NULL)),
    ADD CONSTRAINT ck_employees_sequence CHECK (sequence > 0);
ALTER TABLE hr.contracts
    ADD CONSTRAINT ck_contracts_kind CHECK (kind IN ('Permanent','FixedTerm','PartTime','Seasonal')),
    ADD CONSTRAINT ck_contracts_currency CHECK (currency IN ('TRY','EUR','GBP','USD')),
    ADD CONSTRAINT ck_contracts_gross CHECK (monthly_gross > 0),
    ADD CONSTRAINT ck_contracts_period CHECK (end_date IS NULL OR end_date >= start_date);
ALTER TABLE hr.employee_documents
    ADD CONSTRAINT ck_employee_documents_kind CHECK (kind IN ('Identity','Contract','WorkPermit','Certificate','Other')),
    ADD CONSTRAINT ck_employee_documents_size CHECK (size_bytes > 0 AND size_bytes <= 5242880);
ALTER TABLE hr.credentials
    ADD CONSTRAINT ck_credentials_kind CHECK (kind IN ('WorkPermit','Visa','License','Certificate')),
    ADD CONSTRAINT ck_credentials_dates CHECK (issued_on IS NULL OR issued_on <= expires_on);
ALTER TABLE hr.credential_warnings
    ADD CONSTRAINT ck_credential_warnings_threshold CHECK (threshold_days BETWEEN 0 AND 365);

-- Değer/denetim kayıtları değiştirilemez ve silinemez.
CREATE FUNCTION hr.forbid_change() RETURNS trigger AS $$
BEGIN
    RAISE EXCEPTION '% append-only: % yasak', TG_TABLE_NAME, TG_OP;
END;
$$ LANGUAGE plpgsql;

CREATE TRIGGER contracts_append_only BEFORE UPDATE OR DELETE ON hr.contracts
FOR EACH ROW EXECUTE FUNCTION hr.forbid_change();
CREATE TRIGGER credentials_append_only BEFORE UPDATE OR DELETE ON hr.credentials
FOR EACH ROW EXECUTE FUNCTION hr.forbid_change();
CREATE TRIGGER credential_warnings_append_only BEFORE UPDATE OR DELETE ON hr.credential_warnings
FOR EACH ROW EXECUTE FUNCTION hr.forbid_change();
CREATE TRIGGER employees_no_delete BEFORE DELETE ON hr.employees
FOR EACH ROW EXECUTE FUNCTION hr.forbid_change();
CREATE TRIGGER employee_documents_no_delete BEFORE DELETE ON hr.employee_documents
FOR EACH ROW EXECUTE FUNCTION hr.forbid_change();

-- Personel: kimlik/numara/işe başlama/oluşturma alanları değişmez; işten çıkış geri alınamaz.
CREATE FUNCTION hr.guard_employees() RETURNS trigger AS $$
BEGIN
    IF OLD.status = 'Terminated' THEN
        RAISE EXCEPTION 'employees: işten çıkmış personel değiştirilemez';
    END IF;
    IF ROW(NEW.tenant_id, NEW.id, NEW.sequence, NEW.number, NEW.hire_date, NEW.created_at, NEW.actor_id, NEW.terminal, NEW.reason_code, NEW.correlation_id)
       IS DISTINCT FROM ROW(OLD.tenant_id, OLD.id, OLD.sequence, OLD.number, OLD.hire_date, OLD.created_at, OLD.actor_id, OLD.terminal, OLD.reason_code, OLD.correlation_id) THEN
        RAISE EXCEPTION 'employees: kimlik, numara ve işe başlama alanları değiştirilemez';
    END IF;
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;
CREATE TRIGGER employees_guard BEFORE UPDATE ON hr.employees
FOR EACH ROW EXECUTE FUNCTION hr.guard_employees();

-- Belge: yalnız arşivlenme (false -> true); dosya bilgisi değişmez.
CREATE FUNCTION hr.guard_employee_documents() RETURNS trigger AS $$
BEGIN
    IF OLD.is_archived OR NOT NEW.is_archived
       OR ROW(NEW.tenant_id, NEW.id, NEW.employee_id, NEW.kind, NEW.file_name, NEW.content_type, NEW.size_bytes, NEW.sha256, NEW.storage_key, NEW.uploaded_at, NEW.actor_id, NEW.terminal, NEW.reason_code, NEW.correlation_id)
          IS DISTINCT FROM ROW(OLD.tenant_id, OLD.id, OLD.employee_id, OLD.kind, OLD.file_name, OLD.content_type, OLD.size_bytes, OLD.sha256, OLD.storage_key, OLD.uploaded_at, OLD.actor_id, OLD.terminal, OLD.reason_code, OLD.correlation_id) THEN
        RAISE EXCEPTION 'employee_documents: yalnız arşivleme (false -> true) yapılabilir';
    END IF;
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;
CREATE TRIGGER employee_documents_guard BEFORE UPDATE ON hr.employee_documents
FOR EACH ROW EXECUTE FUNCTION hr.guard_employee_documents();");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Personel/sözleşme/belge/uyarı kaydı (denetim kanıtı) varken geri dönülmez; kayıtlar silinmez.
            migrationBuilder.Sql(@"
DO $$ BEGIN
    IF EXISTS (SELECT 1 FROM hr.employees) THEN
        RAISE EXCEPTION 'İK personel kaydı var; geri dönüş yapılamaz (kayıtlar silinmez).';
    END IF;
END $$;
DROP TRIGGER IF EXISTS employee_documents_guard ON hr.employee_documents;
DROP FUNCTION IF EXISTS hr.guard_employee_documents();
DROP TRIGGER IF EXISTS employees_guard ON hr.employees;
DROP FUNCTION IF EXISTS hr.guard_employees();
DROP TRIGGER IF EXISTS employee_documents_no_delete ON hr.employee_documents;
DROP TRIGGER IF EXISTS employees_no_delete ON hr.employees;
DROP TRIGGER IF EXISTS credential_warnings_append_only ON hr.credential_warnings;
DROP TRIGGER IF EXISTS credentials_append_only ON hr.credentials;
DROP TRIGGER IF EXISTS contracts_append_only ON hr.contracts;
DROP FUNCTION IF EXISTS hr.forbid_change();");

            migrationBuilder.DropTable(
                name: "contracts",
                schema: "hr");

            migrationBuilder.DropTable(
                name: "credential_warnings",
                schema: "hr");

            migrationBuilder.DropTable(
                name: "employee_counters",
                schema: "hr");

            migrationBuilder.DropTable(
                name: "employee_documents",
                schema: "hr");

            migrationBuilder.DropTable(
                name: "inbox_messages",
                schema: "hr");

            migrationBuilder.DropTable(
                name: "outbox_messages",
                schema: "hr");

            migrationBuilder.DropTable(
                name: "credentials",
                schema: "hr");

            migrationBuilder.DropTable(
                name: "employees",
                schema: "hr");
        }
    }
}
