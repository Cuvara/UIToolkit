#!/usr/bin/env python3
"""Build the com.cuvara.uitoolkit source generator and ship it into the package.

Usage: python Tools~/SourceGenerator/build.py [--check]

Runs `dotnet build -c Release` on Cuvara.UIToolkit.SourceGenerator and copies the DLL to
Runtime/Analyzers/Cuvara.UIToolkit.SourceGenerator.dll, the binary Unity loads as a
RoslynAnalyzer (its .meta is committed next to it and is never rewritten here).

Build outputs go to the system temp directory (see Directory.Build.props), never under the
package, which has no .gitignore. --check builds and compares instead of copying: exit 1
when the shipped DLL differs from a fresh build (the build is deterministic).

dotnet runs with its working directory set to this folder, so the global.json next to this
file pins the SDK (10.0.400, rollForward disable) for local rebuilds and for CI alike. The C#
compiler comes from the SDK, so another SDK could produce another DLL. When 10.0.400 is not
installed, dotnet fails with an SDK-not-found error: install it, or move the pin in global.json
together with a rebuilt DLL.
"""
import os
import shutil
import subprocess
import sys
import tempfile

HERE = os.path.dirname(os.path.abspath(__file__))
PACKAGE = os.path.abspath(os.path.join(HERE, "..", ".."))
PROJECT = os.path.join(HERE, "Cuvara.UIToolkit.SourceGenerator", "Cuvara.UIToolkit.SourceGenerator.csproj")
SHIPPED = os.path.join(PACKAGE, "Runtime", "Analyzers", "Cuvara.UIToolkit.SourceGenerator.dll")


def main():
    check = "--check" in sys.argv[1:]
    out = tempfile.mkdtemp(prefix="cuvara-uitk-sourcegen-out-")
    try:
        cmd = ["dotnet", "build", PROJECT, "-c", "Release", "-nologo", "-v", "q", "-o", out]
        print("+ " + " ".join(cmd))
        subprocess.run(cmd, check=True, cwd=HERE)  # cwd=HERE: global.json pins the SDK
        built = os.path.join(out, "Cuvara.UIToolkit.SourceGenerator.dll")
        if not os.path.isfile(built):
            sys.exit("build produced no " + built)

        if check:
            same = os.path.isfile(SHIPPED) and open(built, "rb").read() == open(SHIPPED, "rb").read()
            print(("OK   shipped DLL matches a fresh build: " if same else "FAIL shipped DLL is stale: ") + SHIPPED)
            sys.exit(0 if same else 1)

        os.makedirs(os.path.dirname(SHIPPED), exist_ok=True)
        shutil.copyfile(built, SHIPPED)
        print(f"shipped {os.path.relpath(SHIPPED, PACKAGE)} ({os.path.getsize(SHIPPED)} bytes)")
    finally:
        shutil.rmtree(out, ignore_errors=True)


if __name__ == "__main__":
    main()
