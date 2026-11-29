package com.bench.installer;

import android.app.Activity;
import android.content.Intent;
import android.net.Uri;
import android.os.Build;
import android.os.Bundle;
import android.os.Environment;
import android.os.Handler;
import android.os.Looper;
import android.provider.Settings;
import android.view.Gravity;
import android.view.View;
import android.widget.Button;
import android.widget.LinearLayout;
import android.widget.ScrollView;
import android.widget.TextView;

import java.io.File;
import java.io.FileOutputStream;
import java.io.InputStream;
import java.net.HttpURLConnection;
import java.net.URL;

/**
 * One-button mod installer for Quest.
 * Downloads BenchMod.dll from the release URL and writes it to /sdcard/Mods/,
 * where LemonLoader picks it up on the next game launch.
 */
public class MainActivity extends Activity {

    // Injected by Gradle from GITHUB_REPOSITORY, so the release URL is always correct.
    private static final String DLL_URL = BuildConfig.DLL_URL;
    private static final String MOD_DIR = "/sdcard/Mods";
    private static final String MOD_FILE = "BenchMod.dll";

    // LemonLoader writes its log next to the game's data dir.
    private static final String LOG_PATH =
            "/sdcard/Android/data/" + BuildConfig.GAME_PACKAGE + "/files/MelonLoader/Latest.log";
    // Older LemonLoader builds put it here.
    private static final String LOG_PATH_ALT =
            "/sdcard/MelonLoader/Latest.log";

    private TextView status;
    private Button install;
    private final Handler ui = new Handler(Looper.getMainLooper());

    @Override
    protected void onCreate(Bundle saved) {
        super.onCreate(saved);

        LinearLayout root = new LinearLayout(this);
        root.setOrientation(LinearLayout.VERTICAL);
        root.setPadding(48, 48, 48, 48);

        TextView title = new TextView(this);
        title.setText("BENCH");
        title.setTextSize(32);
        title.setGravity(Gravity.START);
        root.addView(title);

        status = new TextView(this);
        status.setTextSize(16);
        status.setPadding(0, 20, 0, 24);
        status.setText("not installed");
        root.addView(status);

        install = new Button(this);
        install.setText("INSTALL MOD");
        install.setTextSize(18);
        install.setOnClickListener(new View.OnClickListener() {
            @Override public void onClick(View v) { start(); }
        });
        root.addView(install);

        Button remove = new Button(this);
        remove.setText("REMOVE MOD");
        remove.setOnClickListener(new View.OnClickListener() {
            @Override public void onClick(View v) { removeMod(); }
        });
        root.addView(remove);

        Button log = new Button(this);
        log.setText("VIEW LOG");
        log.setOnClickListener(new View.OnClickListener() {
            @Override public void onClick(View v) { showLog(); }
        });
        root.addView(log);

        Button scan = new Button(this);
        scan.setText("SCAN GAME");
        scan.setOnClickListener(new View.OnClickListener() {
            @Override public void onClick(View v) { scanGame(); }
        });
        root.addView(scan);

        Button perms = new Button(this);
        perms.setText("grant file access");
        perms.setOnClickListener(new View.OnClickListener() {
            @Override public void onClick(View v) { askStorage(); }
        });
        root.addView(perms);

        Button game = new Button(this);
        game.setText("open GILLA");
        game.setOnClickListener(new View.OnClickListener() {
            @Override public void onClick(View v) { launchGame(); }
        });
        root.addView(game);

        ScrollView scroll = new ScrollView(this);
        scroll.addView(root);
        setContentView(scroll);
    }

    @Override
    protected void onResume() {
        super.onResume();
        if (!hasStorage()) say("need file access - tap the button");
        else {
            File f = new File(MOD_DIR, MOD_FILE);
            say(f.exists() ? "installed - " + f.length() + " bytes" : "mod not installed");
        }
    }

    private void askStorage() {
        if (Build.VERSION.SDK_INT >= 30) {
            try {
                startActivity(new Intent(Settings.ACTION_MANAGE_APP_ALL_FILES_ACCESS_PERMISSION,
                        Uri.parse("package:" + getPackageName())));
            } catch (Exception e) {
                startActivity(new Intent(Settings.ACTION_MANAGE_ALL_FILES_ACCESS_PERMISSION));
            }
        } else {
            requestPermissions(new String[]{"android.permission.WRITE_EXTERNAL_STORAGE"}, 1);
        }
    }

    private boolean hasStorage() {
        if (Build.VERSION.SDK_INT >= 30) return Environment.isExternalStorageManager();
        return checkSelfPermission("android.permission.WRITE_EXTERNAL_STORAGE")
                == android.content.pm.PackageManager.PERMISSION_GRANTED;
    }

    private void say(String s) {
        ui.post(new Runnable() { @Override public void run() { status.setText(s); } });
    }

    private void removeMod() {
        if (!hasStorage()) { askStorage(); return; }
        File f = new File(MOD_DIR, MOD_FILE);
        if (!f.exists()) { say("nothing to remove"); return; }
        say(f.delete() ? "mod removed - game will launch clean" : "could not delete " + f);
    }

    private void showLog() {
        if (!hasStorage()) { askStorage(); return; }

        File f = new File(LOG_PATH);
        if (!f.exists()) f = new File(LOG_PATH_ALT);
        if (!f.exists()) { say("no log at " + LOG_PATH + "\nhas the game been launched once?"); return; }

        StringBuilder sb = new StringBuilder();
        java.io.BufferedReader r = null;
        try {
            r = new java.io.BufferedReader(new java.io.FileReader(f));
            String line;
            while ((line = r.readLine()) != null) sb.append(line).append('\n');
        } catch (Exception e) {
            say("read failed: " + e.getMessage());
            return;
        } finally {
            if (r != null) try { r.close(); } catch (Exception ignored) { }
        }

        String all = sb.toString();
        // the tail is what matters; the head is Unity boilerplate
        if (all.length() > 12000) all = all.substring(all.length() - 12000);

        TextView tv = new TextView(this);
        tv.setTextSize(11);
        tv.setTextIsSelectable(true);
        tv.setText(all);

        ScrollView sv = new ScrollView(this);
        sv.addView(tv);

        android.app.AlertDialog.Builder b = new android.app.AlertDialog.Builder(this);
        b.setTitle("MelonLoader log");
        b.setView(sv);
        b.setPositiveButton("close", null);
        b.show();
    }

    private void start() {
        if (!hasStorage()) { askStorage(); return; }
        install.setEnabled(false);
        say("downloading...");

        new Thread(new Runnable() {
            @Override public void run() {
                HttpURLConnection c = null;
                try {
                    File dir = new File(MOD_DIR);
                    if (!dir.exists() && !dir.mkdirs()) throw new Exception("cannot create " + MOD_DIR);

                    File tmp = new File(dir, MOD_FILE + ".part");
                    c = (HttpURLConnection) new URL(DLL_URL).openConnection();
                    c.setConnectTimeout(15000);
                    c.setReadTimeout(30000);
                    c.setInstanceFollowRedirects(true);
                    c.setRequestProperty("User-Agent", "BenchInstaller");

                    int code = c.getResponseCode();
                    if (code != 200) throw new Exception("http " + code);

                    long total = c.getContentLengthLong();
                    long got = 0;
                    InputStream in = c.getInputStream();
                    FileOutputStream out = new FileOutputStream(tmp);
                    byte[] buf = new byte[16384];
                    int n;
                    while ((n = in.read(buf)) > 0) {
                        out.write(buf, 0, n);
                        got += n;
                        if (total > 0) say("downloading " + (got * 100 / total) + "%");
                    }
                    out.flush();
                    out.close();
                    in.close();

                    if (got < 4096) throw new Exception("file too small (" + got + " bytes) - wrong url?");

                    File dst = new File(dir, MOD_FILE);
                    if (dst.exists() && !dst.delete()) throw new Exception("cannot replace old mod");
                    if (!tmp.renameTo(dst)) throw new Exception("cannot write " + dst);

                    say("installed - " + got + " bytes");
                } catch (Exception e) {
                    say("failed: " + e.getMessage());
                } finally {
                    if (c != null) c.disconnect();
                    ui.post(new Runnable() { @Override public void run() { install.setEnabled(true); } });
                }
            }
        }).start();
    }

    /**
     * Reads the game's own APK and reports what a mod loader needs to know.
     * PackageManager.sourceDir points at base.apk, which is world readable.
     */
    private String resolveGamePackage() {
        try {
            getPackageManager().getPackageInfo(BuildConfig.GAME_PACKAGE, 0);
            return BuildConfig.GAME_PACKAGE;
        } catch (Exception ignored) { }

        try {
            for (android.content.pm.PackageInfo p : getPackageManager().getInstalledPackages(0)) {
                String n = p.packageName.toLowerCase();
                if (n.contains("gilla") || n.contains("gorilla")) return p.packageName;
            }
        } catch (Exception ignored) { }
        return null;
    }

    private void scanGame() {
        if (!hasStorage()) { askStorage(); return; }

        StringBuilder sb = new StringBuilder();
        try {
            String pkg = resolveGamePackage();
            if (pkg == null) {
                sb.append("no game found.\n\nlooking for: ").append(BuildConfig.GAME_PACKAGE).append('\n');
                sb.append("and any package containing 'gilla'.\n");
                show("game scan", sb.toString());
                return;
            }

            android.content.pm.PackageInfo pi = getPackageManager().getPackageInfo(pkg, 0);

            sb.append("package   ").append(pi.packageName).append('\n');
            sb.append("version   ").append(pi.versionName)
              .append(" (").append(pi.getLongVersionCode()).append(")\n");
            sb.append("apk       ").append(pi.applicationInfo.sourceDir).append('\n');
            sb.append("abis      ");
            String[] abis = android.os.Build.SUPPORTED_ABIS;
            for (int i = 0; i < abis.length; i++) sb.append(abis[i]).append(i + 1 < abis.length ? " " : "");
            sb.append("\n\n");

            String unity = null;
            StringBuilder libs = new StringBuilder();

            java.util.zip.ZipFile zip = new java.util.zip.ZipFile(pi.applicationInfo.sourceDir);
            try {
                java.util.Enumeration<? extends java.util.zip.ZipEntry> en = zip.entries();
                while (en.hasMoreElements()) {
                    java.util.zip.ZipEntry e = en.nextElement();
                    String n = e.getName();
                    if (n.startsWith("lib/") && n.endsWith(".so")) libs.append("  ").append(n).append('\n');
                }

                // globalgamemanagers carries the Unity version as a plain string in its header.
                String[] candidates = {
                        "assets/bin/Data/globalgamemanagers",
                        "assets/bin/Data/data.unity3d"
                };
                for (int c = 0; c < candidates.length && unity == null; c++) {
                    java.util.zip.ZipEntry e = zip.getEntry(candidates[c]);
                    if (e == null) continue;
                    java.io.InputStream in = zip.getInputStream(e);
                    byte[] head = new byte[16384];
                    int read = 0, n;
                    while (read < head.length && (n = in.read(head, read, head.length - read)) > 0) read += n;
                    in.close();

                    String text = new String(head, 0, Math.max(read, 0), "ISO-8859-1");
                    java.util.regex.Matcher m = java.util.regex.Pattern
                            .compile("\\d{4}\\.\\d+\\.\\d+[abfp]\\d+")
                            .matcher(text);
                    if (m.find()) unity = m.group();
                }
            } finally {
                try { zip.close(); } catch (Exception ignored) { }
            }

            sb.append("unity     ").append(unity == null ? "not found in header" : unity).append("\n\n");
            sb.append("native libs\n").append(libs.length() == 0 ? "  none\n" : libs.toString());

            sb.append("\nloader    LemonLoader targets Unity 2021.3 and newer\n");
        } catch (android.content.pm.PackageManager.NameNotFoundException e) {
            sb.append("not installed as: ").append(BuildConfig.GAME_PACKAGE).append("\n\n");
            sb.append("games found on this headset:\n");
            try {
                java.util.List<android.content.pm.PackageInfo> all =
                        getPackageManager().getInstalledPackages(0);
                for (android.content.pm.PackageInfo p : all) {
                    String n = p.packageName.toLowerCase();
                    if (n.contains("gilla") || n.contains("gilla") || n.contains("gorilla")
                            || n.contains("monkey") || n.contains("ape")) {
                        sb.append("  ").append(p.packageName)
                          .append("  v").append(p.versionName).append('\n');
                    }
                }
            } catch (Exception ignored) { }
        } catch (Exception e) {
            sb.append("scan failed: ").append(e).append('\n');
        }

        show("game scan", sb.toString());
    }

    private void show(String title, String body) {
        TextView tv = new TextView(this);
        tv.setTextSize(11);
        tv.setTextIsSelectable(true);
        tv.setText(body);

        ScrollView sv = new ScrollView(this);
        sv.addView(tv);

        android.app.AlertDialog.Builder b = new android.app.AlertDialog.Builder(this);
        b.setTitle(title);
        b.setView(sv);
        b.setPositiveButton("close", null);
        b.show();
    }

    private void launchGame() {
        String pkg = resolveGamePackage();
        if (pkg == null) { say("game not found. check the package name."); return; }
        Intent i = getPackageManager().getLaunchIntentForPackage(pkg);
        if (i == null) { say("no launcher for " + pkg); return; }
        startActivity(i);
    }
}
