"""Run the selected integration scenarios and require a passed result from each one."""

import argparse
from collections import Counter
from pathlib import Path
import subprocess
import xml.etree.ElementTree as ET


TEST_CLASS = "AccountingOffice.IntegrationTests.OfficeTeamFlowTests"
SUITES = {
    "portal": (
        "Portal_profiles_apply_all_settings_and_keep_individual_options_available",
        "Office_controls_portal_uploads_and_document_visibility_independently",
        "Office_can_pause_new_portal_requests_and_reopen_them_without_losing_history",
        "Admitted_room_reuses_chat_and_preserves_document_versions_and_client_isolation",
        "Portal_requires_explicit_independent_permissions_and_revocation_blocks_the_next_range",
    ),
    "dp": (
        "Admission_intake_creates_a_payroll_request_visible_to_the_contact_and_assigned_office",
        "Admission_review_preserves_independent_items_and_hides_internal_history_from_the_portal",
        "Planned_employment_tracks_external_attempts_and_pins_a_linked_receipt_version",
        "Admission_kind_migration_preserves_existing_requests_and_protects_classification",
        "Office_admission_origin_filters_keep_the_selected_origin_after_an_update",
        "Office_intake_opens_admission_without_a_contact_and_preserves_the_real_actor",
        "Payroll_month_opens_once_and_records_the_external_processing_in_the_office",
    ),
}
RESULTS_DIRECTORY = Path("/tmp/portal-validation")


def verify_report(report: Path, test_names: tuple[str, ...]) -> None:
    root = ET.parse(report).getroot()
    results = root.findall("./{*}Results/{*}UnitTestResult")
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
    parser.add_argument("suite", nargs="?", choices=SUITES, default="portal")
    suite = parser.parse_args().suite
    test_names = SUITES[suite]
    RESULTS_DIRECTORY.mkdir(parents=True, exist_ok=True)
    report = RESULTS_DIRECTORY / f"{suite}-validation.trx"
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

    try:
        verify_report(report, test_names)
    except (OSError, ET.ParseError, ValueError) as error:
        print(f"Falha ao validar o relatório TRX: {error}", flush=True)
        return 1

    print(f"Validação aprovada com {len(test_names)} cenários executados: {report}", flush=True)
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
