using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sgt.Modules.HumanResources.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PayrollSeparation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Görev ayrımı: ödeyen, bordroyu oluşturan ve onaylayandan farklı olmalı (Spec 039).
            migrationBuilder.Sql(@"
CREATE OR REPLACE FUNCTION hr.guard_payroll_runs() RETURNS trigger AS $$
BEGIN
    IF ROW(NEW.tenant_id, NEW.id, NEW.year, NEW.month, NEW.rates_id, NEW.requested_at, NEW.actor_id, NEW.terminal, NEW.reason_code, NEW.correlation_id)
       IS DISTINCT FROM ROW(OLD.tenant_id, OLD.id, OLD.year, OLD.month, OLD.rates_id, OLD.requested_at, OLD.actor_id, OLD.terminal, OLD.reason_code, OLD.correlation_id) THEN
        RAISE EXCEPTION 'payroll_runs: istek alanları değiştirilemez';
    END IF;
    IF OLD.status = 'Pending' THEN
        IF NEW.status NOT IN ('Approved','Rejected') OR NEW.decided_by IS NULL OR NEW.decided_by = OLD.actor_id OR NEW.paid_at IS NOT NULL THEN
            RAISE EXCEPTION 'payroll_runs: geçersiz karar (aynı kişinin onayı veya ödeme yasak)';
        END IF;
    ELSIF OLD.status = 'Approved' AND OLD.paid_at IS NULL THEN
        IF NEW.paid_at IS NULL OR NEW.paid_by IS NULL OR NEW.paid_by = OLD.actor_id OR NEW.paid_by = OLD.decided_by OR NEW.status <> 'Approved'
           OR ROW(NEW.decided_by, NEW.decided_at, NEW.decision_terminal, NEW.decision_reason_code, NEW.decision_correlation_id)
              IS DISTINCT FROM ROW(OLD.decided_by, OLD.decided_at, OLD.decision_terminal, OLD.decision_reason_code, OLD.decision_correlation_id) THEN
            RAISE EXCEPTION 'payroll_runs: onaylı koşuda yalnız ödeme yazılabilir; ödeyen oluşturan ve onaylayandan farklı olmalı';
        END IF;
    ELSE
        RAISE EXCEPTION 'payroll_runs: karar/ödeme sonrası değişiklik yasak';
    END IF;
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;
");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
CREATE OR REPLACE FUNCTION hr.guard_payroll_runs() RETURNS trigger AS $$
BEGIN
    IF ROW(NEW.tenant_id, NEW.id, NEW.year, NEW.month, NEW.rates_id, NEW.requested_at, NEW.actor_id, NEW.terminal, NEW.reason_code, NEW.correlation_id)
       IS DISTINCT FROM ROW(OLD.tenant_id, OLD.id, OLD.year, OLD.month, OLD.rates_id, OLD.requested_at, OLD.actor_id, OLD.terminal, OLD.reason_code, OLD.correlation_id) THEN
        RAISE EXCEPTION 'payroll_runs: istek alanları değiştirilemez';
    END IF;
    IF OLD.status = 'Pending' THEN
        IF NEW.status NOT IN ('Approved','Rejected') OR NEW.decided_by IS NULL OR NEW.decided_by = OLD.actor_id OR NEW.paid_at IS NOT NULL THEN
            RAISE EXCEPTION 'payroll_runs: geçersiz karar (aynı kişinin onayı veya ödeme yasak)';
        END IF;
    ELSIF OLD.status = 'Approved' AND OLD.paid_at IS NULL THEN
        IF NEW.paid_at IS NULL OR NEW.status <> 'Approved'
           OR ROW(NEW.decided_by, NEW.decided_at, NEW.decision_terminal, NEW.decision_reason_code, NEW.decision_correlation_id)
              IS DISTINCT FROM ROW(OLD.decided_by, OLD.decided_at, OLD.decision_terminal, OLD.decision_reason_code, OLD.decision_correlation_id) THEN
            RAISE EXCEPTION 'payroll_runs: onaylı koşuda yalnız ödeme yazılabilir';
        END IF;
    ELSE
        RAISE EXCEPTION 'payroll_runs: karar/ödeme sonrası değişiklik yasak';
    END IF;
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;
");

        }
    }
}
