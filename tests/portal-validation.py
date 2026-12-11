"""Run the portal integration scenarios and require a passed result from each one."""

from collections import Counter
from pathlib import Path
import subprocess
import xml.etree.ElementTree as ET


TEST_CLASS = "AccountingOffice.IntegrationTests.OfficeTeamFlowTests"
TEST_NAMES = (
    "Portal_profiles_apply_all_settings_and_keep_individual_options_available",
    "Office_controls_portal_uploads_and_document_visibility_independently",
    "Office_can_pause_new_portal_requests_and_reopen_them_without_losing_history",
    "Admitted_room_reuses_chat_and_preserves_document_versions_and_client_isolation",
    "Portal_requires_explicit_independent_permissions_and_revocation_blocks_the_next_range",
)
RESULTS_DIRECTORY = Path("/tmp/portal-validation")
REPORT_NAME = "portal-validation.trx"


def verify_report(report: Path) -> None:
    root = ET.parse(report).getroot()
    results = root.findall("./{*}Results/{*}UnitTestResult")
    executed = Counter(row.get("testName", "").rsplit(".", 1)[-1] for row in results)
    if executed != Counter(TEST_NAMES):
        missing = list((Counter(TEST_NAMES) - executed).elements())
        unexpected = list((executed - Counter(TEST_NAMES)).elements())
        raise ValueError(f"Cenários ausentes: {missing}. Cenários inesperados ou duplicados: {unexpected}.")

    unsuccessful = [
        f"{row.get('testName')}: {row.get('outcome')}" for row in results if row.get("outcome") != "Passed"
    ]
    if unsuccessful:
        raise ValueError(f"Cenários sem aprovação: {', '.join(unsuccessful)}")


def main() -> int:
    RESULTS_DIRECTORY.mkdir(parents=True, exist_ok=True)
    report = RESULTS_DIRECTORY / REPORT_NAME
    report.unlink(missing_ok=True)
    test_filter = "|".join(f"FullyQualifiedName={TEST_CLASS}.{name}" for name in TEST_NAMES)
    result = subprocess.run([
        "dotnet", "test", "tests/AccountingOffice.IntegrationTests/AccountingOffice.IntegrationTests.csproj",
        "--configuration", "Release", "--no-restore",
        "--filter", test_filter,
        "--logger", f"trx;LogFileName={REPORT_NAME}",
        "--results-directory", str(RESULTS_DIRECTORY),
    ], check=False)
    if result.returncode:
        return result.returncode

    try:
        verify_report(report)
    except (OSError, ET.ParseError, ValueError) as error:
        print(f"Falha ao validar o relatório TRX: {error}", flush=True)
        return 1

    print(f"Validação aprovada com {len(TEST_NAMES)} cenários executados: {report}", flush=True)
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
