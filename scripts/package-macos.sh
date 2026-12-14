#!/bin/sh
# Builds artifacts/Planstash.app with the MCP/CLI binary inside it, and a disk image of it.
# Signs ad hoc by default; set SIGN_IDENTITY to a Developer ID for distribution (notarization is separate).
set -eu
cd "$(dirname "$0")/.."

app=artifacts/Planstash.app
version=$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' Directory.Build.props)
rm -rf "$app"
mkdir -p "$app/Contents/MacOS" "$app/Contents/Resources"
cp src/Planstash.Desktop/Assets/Planstash.icns "$app/Contents/Resources/"

dotnet publish src/Planstash.Desktop -c Release -r osx-arm64 --self-contained -o "$app/Contents/MacOS"
dotnet publish src/Planstash.Cli -c Release -r osx-arm64 --self-contained \
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o artifacts/osx-arm64
cp artifacts/osx-arm64/planstash "$app/Contents/MacOS/planstash"
find "$app" -name '*.pdb' -delete

cat > "$app/Contents/Info.plist" <<PLIST
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
  <key>CFBundleName</key><string>Planstash</string>
  <key>CFBundleIdentifier</key><string>app.planstash.desktop</string>
  <key>CFBundleIconFile</key><string>Planstash</string>
  <key>CFBundleExecutable</key><string>PlanstashDesktop</string>
  <key>CFBundlePackageType</key><string>APPL</string>
  <key>CFBundleShortVersionString</key><string>$version</string>
  <key>CFBundleVersion</key><string>1</string>
  <key>LSMinimumSystemVersion</key><string>14.0</string>
  <key>NSHighResolutionCapable</key><true/>
  <key>CFBundleURLTypes</key>
  <array>
    <dict>
      <key>CFBundleURLName</key><string>app.planstash.desktop</string>
      <key>CFBundleURLSchemes</key><array><string>planstash</string></array>
    </dict>
  </array>
</dict>
</plist>
PLIST

codesign --force --deep --sign "${SIGN_IDENTITY:--}" "$app"
codesign --verify --deep --strict "$app"

image="artifacts/Planstash-v$version-osx-arm64.dmg"
staging=artifacts/dmg
rm -rf "$staging" "$image"
mkdir -p "$staging"
cp -R "$app" "$staging/"
ln -s /Applications "$staging/Applications"
hdiutil create -volname Planstash -srcfolder "$staging" -format UDZO -quiet "$image"
rm -rf "$staging"
echo "$app"
echo "$image"
