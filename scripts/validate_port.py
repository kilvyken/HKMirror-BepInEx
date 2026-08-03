#!/usr/bin/env python3
from __future__ import annotations

import json
import re
import shutil
import subprocess
import sys
import xml.etree.ElementTree as ET
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]


def check(condition: bool, name: str, details: str, results: list[dict]) -> None:
    results.append({"name": name, "ok": bool(condition), "details": details})


def strip_csharp(text: str) -> str:
    out: list[str] = []
    i = 0
    n = len(text)
    state = "code"
    while i < n:
        c = text[i]
        nxt = text[i + 1] if i + 1 < n else ""
        if state == "code":
            if c == "/" and nxt == "/":
                out.extend("  ")
                i += 2
                state = "line_comment"
                continue
            if c == "/" and nxt == "*":
                out.extend("  ")
                i += 2
                state = "block_comment"
                continue
            if c == '@' and nxt == '"':
                out.extend("  ")
                i += 2
                state = "verbatim_string"
                continue
            if c == '"':
                out.append(" ")
                i += 1
                state = "string"
                continue
            if c == "'":
                out.append(" ")
                i += 1
                state = "char"
                continue
            out.append(c)
            i += 1
            continue
        if state == "line_comment":
            if c == "\n":
                out.append("\n")
                state = "code"
            else:
                out.append(" ")
            i += 1
            continue
        if state == "block_comment":
            if c == "*" and nxt == "/":
                out.extend("  ")
                i += 2
                state = "code"
            else:
                out.append("\n" if c == "\n" else " ")
                i += 1
            continue
        if state == "string":
            if c == "\\":
                out.extend("  " if i + 1 < n else " ")
                i += 2
            elif c == '"':
                out.append(" ")
                i += 1
                state = "code"
            else:
                out.append("\n" if c == "\n" else " ")
                i += 1
            continue
        if state == "verbatim_string":
            if c == '"' and nxt == '"':
                out.extend("  ")
                i += 2
            elif c == '"':
                out.append(" ")
                i += 1
                state = "code"
            else:
                out.append("\n" if c == "\n" else " ")
                i += 1
            continue
        if state == "char":
            if c == "\\":
                out.extend("  " if i + 1 < n else " ")
                i += 2
            elif c == "'":
                out.append(" ")
                i += 1
                state = "code"
            else:
                out.append("\n" if c == "\n" else " ")
                i += 1
    if state in {"string", "verbatim_string", "char", "block_comment"}:
        raise ValueError(f"unterminated lexical state: {state}")
    return "".join(out)


def balanced_csharp(path: Path) -> tuple[bool, str]:
    try:
        text = strip_csharp(path.read_text(encoding="utf-8-sig"))
    except Exception as exc:
        return False, str(exc)
    pairs = {')': '(', ']': '[', '}': '{'}
    stack: list[tuple[str, int]] = []
    for index, char in enumerate(text):
        if char in "([{":
            stack.append((char, index))
        elif char in pairs:
            if not stack or stack[-1][0] != pairs[char]:
                return False, f"unexpected {char} at offset {index}"
            stack.pop()
    if stack:
        char, index = stack[-1]
        return False, f"unclosed {char} at offset {index}"
    return True, "balanced"


def property_value(project: Path, name: str) -> str | None:
    tree = ET.parse(project)
    for element in tree.getroot().iter():
        if element.tag.split('}')[-1] == name and element.text:
            return element.text.strip()
    return None


def main() -> int:
    results: list[dict] = []
    main_project = ROOT / "HKMirror" / "HKMirror.csproj"
    generator_project = ROOT / "HKMirror.Generator" / "HKMirror.Generator.csproj"
    solution = ROOT / "HKMirror-BepInEx.sln"

    for project in (main_project, generator_project):
        try:
            ET.parse(project)
            check(True, f"XML parse: {project.name}", "parsed", results)
        except Exception as exc:
            check(False, f"XML parse: {project.name}", str(exc), results)

        check(property_value(project, "TargetFramework") == "net472",
              f"TargetFramework: {project.parent.name}",
              str(property_value(project, "TargetFramework")), results)
        check(property_value(project, "PlatformTarget") == "AnyCPU",
              f"PlatformTarget: {project.parent.name}",
              str(property_value(project, "PlatformTarget")), results)
        check(property_value(project, "Prefer32Bit").lower() == "false",
              f"Prefer32Bit: {project.parent.name}",
              str(property_value(project, "Prefer32Bit")), results)

    check(property_value(main_project, "AssemblyName") == "HKMirror",
          "AssemblyName preserved", str(property_value(main_project, "AssemblyName")), results)
    check(property_value(main_project, "RootNamespace") == "HKMirror",
          "RootNamespace preserved", str(property_value(main_project, "RootNamespace")), results)
    check(property_value(main_project, "AssemblyVersion") == "2.1.0.0",
          "AssemblyVersion preserved", str(property_value(main_project, "AssemblyVersion")), results)

    sln = solution.read_text(encoding="utf-8-sig")
    required_mappings = [
        "Debug|Any CPU.ActiveCfg = Debug|Any CPU",
        "Debug|Any CPU.Build.0 = Debug|Any CPU",
        "Release|Any CPU.ActiveCfg = Release|Any CPU",
        "Release|Any CPU.Build.0 = Release|Any CPU",
    ]
    for mapping in required_mappings:
        check(sln.count(mapping) == 2, "Solution mapping", f"{mapping}: count={sln.count(mapping)}", results)
    check("x64" not in sln, "No accidental x64 solution mapping", "x64 absent", results)

    required_files = [
        "README.md", "PORTING_NOTES.md", "COMPATIBILITY.md", "VALIDATION.md", "NOTICE.md", "LICENSE",
        "HKMirror/Plugin.cs", "HKMirror/PlayerDataAccess.cs", "HKMirror/Runtime/HookRuntime.cs",
        "HKMirror.Generator/Program.cs", "HKMirror.Generator/HookEmitter.cs",
        "build.ps1", "build.sh",
    ]
    for relative in required_files:
        check((ROOT / relative).exists(), "Required file", relative, results)

    bash_check = subprocess.run(["bash", "-n", str(ROOT / "build.sh")], capture_output=True, text=True)
    check(bash_check.returncode == 0, "build.sh syntax",
          "valid" if bash_check.returncode == 0 else (bash_check.stderr.strip() or "bash -n failed"), results)

    plugin_text = (ROOT / "HKMirror" / "Plugin.cs").read_text(encoding="utf-8-sig")
    check("BaseUnityPlugin" in plugin_text and "BepInPlugin" in plugin_text,
          "BepInEx entry point", "BaseUnityPlugin + BepInPlugin present", results)
    hook_emitter_text = (ROOT / "HKMirror.Generator" / "HookEmitter.cs").read_text(encoding="utf-8-sig")
    check("new Hook(" in hook_emitter_text and "HookEndpointManager.Modify" in hook_emitter_text,
          "Hook backends", "RuntimeDetour Hook + HookEndpointManager present", results)
    check("hookArgs." in hook_emitter_text,
          "BeforeOrig argument propagation", "mutated generated Params values are forwarded", results)

    generated_sources = sorted((ROOT / "HKMirror" / "Generated").rglob("*.g.cs"))
    check(not generated_sources, "Generated source directory is clean",
          "no version-bound .g.cs files bundled" if not generated_sources else ", ".join(str(x) for x in generated_sources), results)

    cs_files = sorted(ROOT.glob("**/*.cs"))
    balance_failures = []
    for path in cs_files:
        ok, detail = balanced_csharp(path)
        if not ok:
            balance_failures.append(f"{path.relative_to(ROOT)}: {detail}")
    check(not balance_failures, "C# lexical bracket balance",
          "all balanced" if not balance_failures else "; ".join(balance_failures), results)

    main_sources = "\n".join(path.read_text(encoding="utf-8-sig") for path in (ROOT / "HKMirror").glob("**/*.cs"))
    forbidden_patterns = {
        "Modding API namespace": r"\busing\s+Modding\s*;|\bModding\.",
        "MMHOOK assembly dependency": r"MMHOOK_(?:Assembly-CSharp|PlayMaker)",
        "Direct generated On namespace dependency": r"\busing\s+On\s*;|\bOn\.[A-Za-z_]",
        "Direct generated IL namespace dependency": r"\busing\s+IL\s*;|\bIL\.[A-Za-z_]",
    }
    for label, pattern in forbidden_patterns.items():
        matches = re.findall(pattern, main_sources)
        check(not matches, label, f"matches={len(matches)}", results)

    binary_files = [
        path.relative_to(ROOT).as_posix()
        for path in ROOT.rglob("*")
        if path.is_file() and path.suffix.lower() in {".dll", ".exe", ".pdb", ".mdb"}
    ]
    check(not binary_files, "No bundled third-party/game binaries",
          "none" if not binary_files else ", ".join(binary_files), results)

    compiler_names = ["dotnet", "msbuild", "xbuild", "mcs", "csc"]
    available = [name for name in compiler_names if shutil.which(name)]
    check(bool(available), "C# compiler available for real build",
          ", ".join(available) if available else "none in validation environment", results)

    report = {
        "root": str(ROOT),
        "summary": {
            "checks": len(results),
            "passed": sum(1 for item in results if item["ok"]),
            "failed": sum(1 for item in results if not item["ok"]),
            "expected_environmental_failures": ["C# compiler available for real build"] if not available else [],
        },
        "results": results,
    }
    output = ROOT / "validation-report.json"
    output.write_text(json.dumps(report, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")

    for item in results:
        marker = "PASS" if item["ok"] else "FAIL"
        print(f"[{marker}] {item['name']}: {item['details']}")
    print(f"Wrote {output}")

    hard_failures = [item for item in results if not item["ok"] and item["name"] != "C# compiler available for real build"]
    return 1 if hard_failures else 0


if __name__ == "__main__":
    sys.exit(main())
