using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sgt.Modules.HumanResources.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class EmployeeAnonymizationHardening : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "terminated_recorded_at",
                schema: "hr",
                table: "employees",
                type: "timestamp with time zone",
                nullable: true);

            // Spec 054 (güvenlik taraması): (1) saklama süresi sunucuda kaydedilen çıkış anına bağlanır; (2) çalışana bağlı kişisel veri aynı işlemde maskelenir.
            // Tetikleyici carve-out'ları YALNIZ ilgili personel anonimleşmişse ve yalnız belirtilen alan '[anonim]'/ANON-* olarak değişiyorsa açıktır.
            migrationBuilder.Sql(@"
ALTER TABLE hr.employees DISABLE TRIGGER employees_guard;
UPDATE hr.employees SET terminated_recorded_at = now() WHERE status = 'Terminated' AND terminated_recorded_at IS NULL;
ALTER TABLE hr.employees ENABLE TRIGGER employees_guard;
ALTER TABLE hr.employees ADD CONSTRAINT ck_employees_terminated_recorded CHECK ((status = 'Terminated') = (terminated_recorded_at IS NOT NULL));

CREATE OR REPLACE FUNCTION hr.guard_candidates() RETURNS trigger AS $$
BEGIN
    IF NEW.first_name = 'ANON' AND OLD.first_name <> 'ANON' AND NEW.last_name LIKE 'ANON-%' AND NEW.contact_encrypted IS NULL AND OLD.hired_employee_id IS NOT NULL
       AND EXISTS (SELECT 1 FROM hr.employees e WHERE e.tenant_id = NEW.tenant_id AND e.id = OLD.hired_employee_id AND e.anonymized_at IS NOT NULL)
       AND ROW(NEW.tenant_id, NEW.id, NEW.position, NEW.created_at, NEW.actor_id, NEW.terminal, NEW.reason_code, NEW.correlation_id, NEW.stage, NEW.revision, NEW.hired_employee_id)
           IS NOT DISTINCT FROM ROW(OLD.tenant_id, OLD.id, OLD.position, OLD.created_at, OLD.actor_id, OLD.terminal, OLD.reason_code, OLD.correlation_id, OLD.stage, OLD.revision, OLD.hired_employee_id) THEN
        RETURN NEW;
    END IF;
    IF ROW(NEW.tenant_id, NEW.id, NEW.first_name, NEW.last_name, NEW.contact_encrypted, NEW.position, NEW.created_at, NEW.actor_id, NEW.terminal, NEW.reason_code, NEW.correlation_id)
       IS DISTINCT FROM ROW(OLD.tenant_id, OLD.id, OLD.first_name, OLD.last_name, OLD.contact_encrypted, OLD.position, OLD.created_at, OLD.actor_id, OLD.terminal, OLD.reason_code, OLD.correlation_id)
       OR NEW.revision <> OLD.revision + 1
       OR NOT (
            (OLD.stage = 'Applied' AND NEW.stage IN ('Interview','Rejected','Withdrawn'))
         OR (OLD.stage = 'Interview' AND NEW.stage IN ('Offer','Rejected','Withdrawn'))
         OR (OLD.stage = 'Offer' AND NEW.stage IN ('Hired','Rejected','Withdrawn'))) THEN
        RAISE EXCEPTION 'candidates: geçersiz aşama geçişi veya değiştirilemez alan';
    END IF;
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;

CREATE OR REPLACE FUNCTION hr.guard_employee_documents() RETURNS trigger AS $$
BEGIN
    IF NEW.file_name LIKE 'ANON-%' AND OLD.file_name NOT LIKE 'ANON-%'
       AND EXISTS (SELECT 1 FROM hr.employees e WHERE e.tenant_id = NEW.tenant_id AND e.id = OLD.employee_id AND e.anonymized_at IS NOT NULL)
       AND ROW(NEW.tenant_id, NEW.id, NEW.employee_id, NEW.kind, NEW.content_type, NEW.size_bytes, NEW.sha256, NEW.storage_key, NEW.uploaded_at, NEW.actor_id, NEW.terminal, NEW.reason_code, NEW.correlation_id, NEW.is_archived)
           IS NOT DISTINCT FROM ROW(OLD.tenant_id, OLD.id, OLD.employee_id, OLD.kind, OLD.content_type, OLD.size_bytes, OLD.sha256, OLD.storage_key, OLD.uploaded_at, OLD.actor_id, OLD.terminal, OLD.reason_code, OLD.correlation_id, OLD.is_archived) THEN
        RETURN NEW;
    END IF;
    IF OLD.is_archived OR NOT NEW.is_archived
       OR ROW(NEW.tenant_id, NEW.id, NEW.employee_id, NEW.kind, NEW.file_name, NEW.content_type, NEW.size_bytes, NEW.sha256, NEW.storage_key, NEW.uploaded_at, NEW.actor_id, NEW.terminal, NEW.reason_code, NEW.correlation_id)
          IS DISTINCT FROM ROW(OLD.tenant_id, OLD.id, OLD.employee_id, OLD.kind, OLD.file_name, OLD.content_type, OLD.size_bytes, OLD.sha256, OLD.storage_key, OLD.uploaded_at, OLD.actor_id, OLD.terminal, OLD.reason_code, OLD.correlation_id) THEN
        RAISE EXCEPTION 'employee_documents: yalnız arşivleme (false -> true) yapılabilir';
    END IF;
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;

DROP TRIGGER performance_reviews_append_only ON hr.performance_reviews;
CREATE TRIGGER performance_reviews_no_delete BEFORE DELETE ON hr.performance_reviews FOR EACH ROW EXECUTE FUNCTION hr.forbid_change();
CREATE FUNCTION hr.guard_performance_reviews() RETURNS trigger AS $$
BEGIN
    IF NEW.comment = '[anonim]' AND OLD.comment <> '[anonim]'
       AND EXISTS (SELECT 1 FROM hr.employees e WHERE e.tenant_id = NEW.tenant_id AND e.id = OLD.employee_id AND e.anonymized_at IS NOT NULL)
       AND ROW(NEW.tenant_id, NEW.id, NEW.employee_id, NEW.period_start, NEW.period_end, NEW.score, NEW.recorded_at, NEW.actor_id, NEW.terminal, NEW.reason_code, NEW.correlation_id)
           IS NOT DISTINCT FROM ROW(OLD.tenant_id, OLD.id, OLD.employee_id, OLD.period_start, OLD.period_end, OLD.score, OLD.recorded_at, OLD.actor_id, OLD.terminal, OLD.reason_code, OLD.correlation_id) THEN
        RETURN NEW;
    END IF;
    RAISE EXCEPTION 'performance_reviews append-only: yalnız anonimleşen personelin yorumu maskelenebilir';
END;
$$ LANGUAGE plpgsql;
CREATE TRIGGER performance_reviews_guard BEFORE UPDATE ON hr.performance_reviews FOR EACH ROW EXECUTE FUNCTION hr.guard_performance_reviews();

DROP TRIGGER discipline_records_append_only ON hr.discipline_records;
CREATE TRIGGER discipline_records_no_delete BEFORE DELETE ON hr.discipline_records FOR EACH ROW EXECUTE FUNCTION hr.forbid_change();
CREATE FUNCTION hr.guard_discipline_records() RETURNS trigger AS $$
BEGIN
    IF NEW.description = '[anonim]' AND OLD.description <> '[anonim]'
       AND EXISTS (SELECT 1 FROM hr.employees e WHERE e.tenant_id = NEW.tenant_id AND e.id = OLD.employee_id AND e.anonymized_at IS NOT NULL)
       AND ROW(NEW.tenant_id, NEW.id, NEW.employee_id, NEW.kind, NEW.""date"", NEW.recorded_at, NEW.actor_id, NEW.terminal, NEW.reason_code, NEW.correlation_id)
           IS NOT DISTINCT FROM ROW(OLD.tenant_id, OLD.id, OLD.employee_id, OLD.kind, OLD.""date"", OLD.recorded_at, OLD.actor_id, OLD.terminal, OLD.reason_code, OLD.correlation_id) THEN
        RETURN NEW;
    END IF;
    RAISE EXCEPTION 'discipline_records append-only: yalnız anonimleşen personelin açıklaması maskelenebilir';
END;
$$ LANGUAGE plpgsql;
CREATE TRIGGER discipline_records_guard BEFORE UPDATE ON hr.discipline_records FOR EACH ROW EXECUTE FUNCTION hr.guard_discipline_records();

CREATE OR REPLACE FUNCTION hr.guard_staff_gaming_bans() RETURNS trigger AS $$
BEGIN
    IF NEW.reason = '[anonim]' AND OLD.reason <> '[anonim]'
       AND EXISTS (SELECT 1 FROM hr.employees e WHERE e.tenant_id = NEW.tenant_id AND e.id = OLD.employee_id AND e.anonymized_at IS NOT NULL)
       AND ROW(NEW.tenant_id, NEW.id, NEW.added_at, NEW.actor_id, NEW.terminal, NEW.reason_code, NEW.correlation_id, NEW.employee_id, NEW.removed_by, NEW.removed_at, NEW.removed_terminal, NEW.removed_reason_code, NEW.removed_correlation_id)
           IS NOT DISTINCT FROM ROW(OLD.tenant_id, OLD.id, OLD.added_at, OLD.actor_id, OLD.terminal, OLD.reason_code, OLD.correlation_id, OLD.employee_id, OLD.removed_by, OLD.removed_at, OLD.removed_terminal, OLD.removed_reason_code, OLD.removed_correlation_id) THEN
        RETURN NEW;
    END IF;
    IF OLD.removed_at IS NOT NULL OR NEW.removed_at IS NULL OR NEW.removed_by IS NULL OR NEW.removed_by = OLD.actor_id
       OR ROW(NEW.tenant_id, NEW.id, NEW.added_at, NEW.actor_id, NEW.terminal, NEW.reason_code, NEW.correlation_id, NEW.employee_id, NEW.reason) IS DISTINCT FROM ROW(OLD.tenant_id, OLD.id, OLD.added_at, OLD.actor_id, OLD.terminal, OLD.reason_code, OLD.correlation_id, OLD.employee_id, OLD.reason) THEN
        RAISE EXCEPTION 'staff_gaming_bans: yalnız ekleyenden farklı kişi bir kez kaldırabilir; diğer alanlar değişmez';
    END IF;
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
DROP TRIGGER IF EXISTS discipline_records_guard ON hr.discipline_records;
DROP FUNCTION IF EXISTS hr.guard_discipline_records();
DROP TRIGGER IF EXISTS discipline_records_no_delete ON hr.discipline_records;
CREATE TRIGGER discipline_records_append_only BEFORE UPDATE OR DELETE ON hr.discipline_records FOR EACH ROW EXECUTE FUNCTION hr.forbid_change();
DROP TRIGGER IF EXISTS performance_reviews_guard ON hr.performance_reviews;
DROP FUNCTION IF EXISTS hr.guard_performance_reviews();
DROP TRIGGER IF EXISTS performance_reviews_no_delete ON hr.performance_reviews;
CREATE TRIGGER performance_reviews_append_only BEFORE UPDATE OR DELETE ON hr.performance_reviews FOR EACH ROW EXECUTE FUNCTION hr.forbid_change();
ALTER TABLE hr.employees DROP CONSTRAINT IF EXISTS ck_employees_terminated_recorded;");

            migrationBuilder.DropColumn(
                name: "terminated_recorded_at",
                schema: "hr",
                table: "employees");
        }
    }
}
