#!/bin/bash
# Build AZDownloader.exe (net48 WinForms) on Linux with Roslyn + Mono's 4.8 reference assemblies
set -e
SRC=${1:-/home/claude/src/app}; OUT=${2:-/home/claude/build/out}
R=/usr/lib/mono/4.8-api
mkdir -p $OUT
REFS=""
for a in mscorlib System System.Core System.Drawing System.Windows.Forms System.Web.Extensions System.IO.Compression System.IO.Compression.FileSystem System.Net.Http System.Xml System.Management System.Security System.Runtime.Serialization; do REFS="$REFS -r:$R/$a.dll"; done
for f in $R/Facades/*.dll; do REFS="$REFS -r:$f"; done
dotnet /usr/lib/dotnet/sdk/8.0.134/Roslyn/bincore/csc.dll -nologo -noconfig -nostdlib+ -target:winexe -langversion:12 -unsafe+ -optimize+ \
  -platform:anycpu -nowarn:CS1701,CS1702,CS8632,CS0618 \
  -win32icon:$SRC/app.ico -win32manifest:$SRC/app.manifest $REFS -out:$OUT/AZDownloader.exe $(find $SRC -name "*.cs" -not -path "*/obj/*")
