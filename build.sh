#!/usr/bin/env bash
# Cross-builds ChristmasTree.exe on Linux/macOS with Mono (apt install mono-devel).
# The result runs on Windows' built-in .NET Framework 4.x.
set -euo pipefail
cd "$(dirname "$0")/src"
API=/usr/lib/mono/4.8-api
mcs -nostdlib -lib:"$API" \
    -r:"$API/mscorlib.dll" -r:"$API/System.dll" -r:"$API/System.Drawing.dll" -r:"$API/System.Windows.Forms.dll" \
    -target:winexe -optimize+ -win32icon:tree.ico -resource:tree.ico,tree.ico \
    -out:../ChristmasTree.exe Program.cs Renderer.cs RealTree.cs Diag.cs
echo "Built ChristmasTree.exe"

# Optional: render a still frame to check the drawing without Windows (needs libgdiplus):
#   TREE_STYLE=real TREE_W=520 mono ../ChristmasTree.exe --render-test frame.png 30
