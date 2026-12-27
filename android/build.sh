#!/usr/bin/env bash
# Compile Télécommande LG sans Gradle ni bibliothèque.
# Prérequis : JDK 17+, zip, SDK Android (build-tools 35+, platform 34+).
#   KS_PASS='mot de passe' ANDROID_HOME=/chemin/sdk ./build.sh
set -euo pipefail
cd "$(dirname "$0")"
VERSION_CODE=7
VERSION_NAME=1.6
SDK="${ANDROID_HOME:-$HOME/Android/Sdk}"
BT="${SDK_BT:-$(ls -d "$SDK"/build-tools/* 2>/dev/null | sort -V | tail -1)}"
JAR="${SDK_JAR:-$(ls "$SDK"/platforms/android-*/android.jar 2>/dev/null | sort -V | tail -1)}"
KEYSTORE="${KEYSTORE:-telecommande-lg.jks}"
: "${KS_PASS:?Définis KS_PASS, le mot de passe de ta clé de signature}"
export KS_PASS
[ -d "$BT" ] && [ -f "$JAR" ] || { echo "SDK Android introuvable (ANDROID_HOME)"; exit 1; }
if [ ! -f "$KEYSTORE" ]; then
  keytool -genkeypair -keystore "$KEYSTORE" -alias telecommande -storepass:env KS_PASS -keypass:env KS_PASS \
    -keyalg RSA -keysize 3072 -validity 12000 -dname "CN=Telecommande LG"
  echo "Nouvelle clé : $KEYSTORE. Garde-la hors du dépôt, elle sert à toutes les mises à jour."
fi

rm -rf build
mkdir -p build/gen build/classes build/dex
"$BT/aapt2" compile --dir res -o build/res.zip
"$BT/aapt2" link -I "$JAR" --manifest AndroidManifest.xml --java build/gen \
  --min-sdk-version 26 --target-sdk-version 34 --version-code $VERSION_CODE --version-name $VERSION_NAME \
  -o build/base.apk build/res.zip
javac -nowarn --release 11 -encoding UTF-8 -classpath "$JAR" -d build/classes \
  $(find src build/gen -name '*.java')
"$BT/d8" --release --min-api 26 --lib "$JAR" --output build/dex $(find build/classes -name '*.class')
(cd build/dex && zip -q ../base.apk classes.dex)
"$BT/zipalign" -f -p 4 build/base.apk build/aligne.apk
"$BT/apksigner" sign --ks "$KEYSTORE" --ks-key-alias telecommande --ks-pass env:KS_PASS \
  --out "build/TelecommandeLG-$VERSION_NAME.apk" build/aligne.apk
"$BT/apksigner" verify --verbose "build/TelecommandeLG-$VERSION_NAME.apk" | head -4
