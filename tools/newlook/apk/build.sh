set -e; cd /home/claude/apk; J=/usr/lib/android-sdk/platforms/android-23/android.jar; rm -rf out; mkdir -p out/c
javac -nowarn -source 8 -target 8 -bootclasspath $J -sourcepath stub -implicit:none -d out/c src/com/ahwa/preview/Main.java 2>&1 | grep -v "warning\|Picked" || true
dalvik-exchange --dex --output=out/classes.dex out/c
aapt package -f -0 arsc -0 jpg -0 png -M AndroidManifest.xml -S res -A assets -I $J -F out/a.apk; (cd out; aapt add a.apk classes.dex >/dev/null)
zipalign -f -p 4 out/a.apk out/b.apk; [ -f debug.jks ] || keytool -genkeypair -keystore debug.jks -storepass android -keypass android -alias preview -dname "CN=Board Battles preview" -keyalg RSA -keysize 2048 -validity 10000 2>/dev/null
apksigner sign --ks debug.jks --ks-pass pass:android --key-pass pass:android --out out/BoardBattles-new-look-test.apk out/b.apk 2>&1 | grep -v Picked || true
apksigner verify -v out/BoardBattles-new-look-test.apk 2>&1 | grep -E "Verif|v[123] " ; aapt dump badging out/BoardBattles-new-look-test.apk | grep -E "package|sdk|target|label|launch"; ls -la out/*.apk
