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

    private TextView status;
    private Button install;
    private final Handler ui = new Handler(Looper.getMainLooper());

    @Override
    protected void onCreate(Bundle saved) {
        super.onCreate(saved);

        LinearLayout root = new LinearLayout(this);
        root.setOrientation(LinearLayout.VERTICAL);
        root.setPadding(48, 64, 48, 48);

        TextView title = new TextView(this);
        title.setText("BENCH");
        title.setTextSize(34);
        title.setGravity(Gravity.START);
        root.addView(title);

        status = new TextView(this);
        status.setTextSize(17);
        status.setPadding(0, 24, 0, 32);
        status.setText("not installed");
        root.addView(status);

        install = new Button(this);
        install.setText("INSTALL MOD");
        install.setTextSize(20);
        install.setOnClickListener(new View.OnClickListener() {
            @Override public void onClick(View v) { start(); }
        });
        root.addView(install);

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
        else if (new File(MOD_DIR, MOD_FILE).exists()) say("installed - " + MOD_DIR + "/" + MOD_FILE);
        else say("ready to install");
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
        if (Build.VERSION.SDK_INT >= 30)
            return Environment.isExternalStorageManager();
        return checkSelfPermission("android.permission.WRITE_EXTERNAL_STORAGE")
                == android.content.pm.PackageManager.PERMISSION_GRANTED;
    }

    private void say(String s) {
        ui.post(new Runnable() { @Override public void run() { status.setText(s); } });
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

                    say("installed - " + (got / 1024) + " KB");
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
        // LemonLoader patches the game's own package; launching by intent needs the real name.
        Intent i = getPackageManager().getLaunchIntentForPackage(BuildConfig.GAME_PACKAGE);
        if (i == null) { say("game not installed, or package name is wrong: " + BuildConfig.GAME_PACKAGE); return; }
        startActivity(i);
    }
}
