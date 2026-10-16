#!/usr/bin/env python3
"""Merge Cobertura line hits from multiple test projects and publish a CI summary."""

from __future__ import annotations

import argparse
import os
import xml.etree.ElementTree as ET
from collections import defaultdict
from pathlib import Path


def layer_for(filename: str) -> str:
    normalized = filename.replace("\\", "/")
    for layer in ("Domain", "Application", "Infrastructure", "Api"):
        if f"AccountingOffice.{layer}/" in normalized:
            return layer
    return "Other"


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("results", type=Path)
    parser.add_argument("--minimum", type=float, default=0.0)
    args = parser.parse_args()

    reports = sorted(args.results.glob("**/coverage.cobertura.xml"))
    if not reports:
        raise SystemExit("Nenhum relatório coverage.cobertura.xml foi encontrado.")

    hits: dict[tuple[str, int], int] = {}
    for report in reports:
        root = ET.parse(report).getroot()
        for class_node in root.findall(".//class"):
            filename = class_node.attrib.get("filename", "unknown")
            for line in class_node.findall("./lines/line"):
                key = (filename, int(line.attrib["number"]))
                hits[key] = max(hits.get(key, 0), int(line.attrib.get("hits", "0")))

    by_layer: dict[str, list[int]] = defaultdict(lambda: [0, 0])
    for (filename, _), count in hits.items():
        layer = layer_for(filename)
        if layer == "Other":
            continue
        by_layer[layer][1] += 1
        by_layer[layer][0] += int(count > 0)

    covered = sum(value[0] for value in by_layer.values())
    total = sum(value[1] for value in by_layer.values())
    percentage = covered * 100 / total if total else 0.0

    rows = [
        "## Cobertura .NET",
        "",
        "| Camada | Linhas | Cobertas | Cobertura |",
        "| --- | ---: | ---: | ---: |",
    ]
    for layer in ("Domain", "Application", "Infrastructure", "Api"):
        layer_covered, layer_total = by_layer[layer]
        layer_percentage = layer_covered * 100 / layer_total if layer_total else 0.0
        rows.append(f"| {layer} | {layer_total} | {layer_covered} | {layer_percentage:.1f}% |")
    rows.append(f"| **Total** | **{total}** | **{covered}** | **{percentage:.1f}%** |")
    summary = "\n".join(rows) + "\n"
    print(summary)

    summary_path = os.environ.get("GITHUB_STEP_SUMMARY")
    if summary_path:
        with open(summary_path, "a", encoding="utf-8") as summary_file:
            summary_file.write(summary)

    if percentage + 1e-9 < args.minimum:
        print(f"Cobertura {percentage:.1f}% abaixo do mínimo {args.minimum:.1f}%.")
        return 1
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
