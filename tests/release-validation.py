"""Run the selected integration scenarios and require a passed result from each one."""

import argparse
from collections import Counter
import os
from pathlib import Path
import subprocess
import xml.etree.ElementTree as ET


TEST_CLASS = "AccountingOffice.IntegrationTests.OfficeTeamFlowTests"
TESTS_BY_MODULE = {
    "dp": (
        "Admission_intake_creates_a_payroll_request_visible_to_the_contact_and_assigned_office",
        "Admission_review_preserves_independent_items_and_hides_internal_history_from_the_portal",
        "Planned_employment_tracks_external_attempts_and_pins_a_linked_receipt_version",
        "Admission_kind_migration_preserves_existing_requests_and_protects_classification",
        "Office_admission_origin_filters_keep_the_selected_origin_after_an_update",
        "Office_intake_opens_admission_without_a_contact_and_preserves_the_real_actor",
        "Payroll_month_opens_once_and_records_the_external_processing_in_the_office",
    ),
    "fiscal": (
        "Office_opens_fiscal_request_and_records_approval_without_a_portal_contact",
        "Fiscal_closing_preserves_the_selected_model_and_only_counts_one_authorized_release",
        "Fiscal_reconciliation_compares_two_files_without_an_erp_connection",
    ),
    "contabil": (
        "Accounting_month_tracks_pending_items_and_records_the_reviewer",
        "Chart_of_accounts_preserves_client_codes_when_adding_starter_accounts",
        "Journal_keeps_a_balanced_entry_on_retry_and_blocks_new_entries_after_review",
        "Journal_summarizes_debits_and_credits_and_filters_both_sides_of_an_inactive_account",
        "Journal_reversal_preserves_original_and_is_idempotent_with_an_inactive_account",
        "Journal_export_respects_the_account_and_office_access_and_preserves_reversal_links",
        "Journal_filters_inclusive_dates_and_exports_only_the_visible_account_entries",
        "Journal_balance_carries_prior_entries_and_keeps_hidden_movements_in_the_running_balance",
        "Trial_balance_includes_prior_balances_and_reversals_for_the_selected_client",
        "Monthly_result_uses_only_current_revenue_and_expense_movements",
        "Accounting_position_includes_untransferred_result_without_counting_transfers_twice",
        "Cash_movement_excludes_transfers_between_selected_accounts_from_inflows_and_outflows",
    ),
}
RESULTS_DIRECTORY = Path("/tmp/release-validation")


def verify_report(report: Path, test_names: tuple[str, ...]) -> None:
    root = ET.parse(report).getroot()
    results = root.findall("./{*}Results/{*}UnitTestResult")
    summary = root.find("./{*}ResultSummary")
    if summary is not None and summary.get("outcome") not in ("Completed", "Passed"):
        raise ValueError(f"Resultado geral da rodada: {summary.get('outcome')}")
    executed = Counter(row.get("testName", "").rsplit(".", 1)[-1] for row in results)
    expected = Counter(test_names)
    if executed != expected:
        missing = list((expected - executed).elements())
        unexpected = list((executed - expected).elements())
        raise ValueError(f"Cenários ausentes: {missing}. Cenários inesperados ou duplicados: {unexpected}.")

    unsuccessful = [
        f"{row.get('testName')}: {row.get('outcome')}" for row in results if row.get("outcome") != "Passed"
    ]
    if unsuccessful:
        raise ValueError(f"Cenários sem aprovação: {', '.join(unsuccessful)}")


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--report", type=Path, help="Conferir um TRX salvo sem executar testes")
    parser.add_argument("--module", type=str.lower, choices=["todos", *TESTS_BY_MODULE])
    args = parser.parse_args()
    module = args.module or ("todos" if args.report else os.environ.get("ACCOUNTING_RELEASE_MODULE", "todos"))
    if module == "todos":
        test_names = tuple(name for group in TESTS_BY_MODULE.values() for name in group)
    elif module in TESTS_BY_MODULE:
        test_names = TESTS_BY_MODULE[module]
    else:
        print(f"Módulo de homologação inválido: {module}", flush=True)
        return 1

    print(f"Homologação de {module}: {len(test_names)} cenários esperados.", flush=True)
    if args.report:
        return check_report(args.report, test_names)

    RESULTS_DIRECTORY.mkdir(parents=True, exist_ok=True)
    report = RESULTS_DIRECTORY / "release-validation.trx"
    report.unlink(missing_ok=True)
    test_filter = "|".join(f"FullyQualifiedName={TEST_CLASS}.{name}" for name in test_names)
    result = subprocess.run([
        "dotnet", "test", "tests/AccountingOffice.IntegrationTests/AccountingOffice.IntegrationTests.csproj",
        "--configuration", "Release", "--no-restore",
        "--filter", test_filter,
        "--logger", f"trx;LogFileName={report.name}",
        "--results-directory", str(RESULTS_DIRECTORY),
    ], check=False)
    if result.returncode:
        return result.returncode

    return check_report(report, test_names)


def check_report(report: Path, test_names: tuple[str, ...]) -> int:
    try:
        verify_report(report, test_names)
    except (OSError, ET.ParseError, ValueError) as error:
        print(f"Falha ao validar o relatório TRX: {error}", flush=True)
        return 1

    print(f"TRX conferido com {len(test_names)} cenários aprovados: {report}", flush=True)
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
