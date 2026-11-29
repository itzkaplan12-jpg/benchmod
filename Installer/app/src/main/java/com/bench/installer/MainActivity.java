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

    private void launchGame() {
        Intent i = getPackageManager().getLaunchIntentForPackage(BuildConfig.GAME_PACKAGE);
        if (i == null) { say("game not installed, or package name is wrong: " + BuildConfig.GAME_PACKAGE); return; }
        startActivity(i);
    }
}
