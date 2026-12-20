package org.ppsspp.ppsspp;

import android.app.AlertDialog;
import android.content.Intent;
import android.net.Uri;
import android.util.Base64;
import android.widget.Toast;
import androidx.core.content.FileProvider;
import java.io.*;
import java.math.BigInteger;
import java.net.URL;
import java.nio.charset.StandardCharsets;
import java.security.*;
import java.security.spec.RSAPublicKeySpec;
import java.util.concurrent.atomic.AtomicBoolean;
import javax.net.ssl.HttpsURLConnection;

final class MontickUpdate {
    private static final String CHANNEL = "https://descargas.montick.app/update/ppsspp/";
    private static final AtomicBoolean checked = new AtomicBoolean();
    private static final int LIMIT = 128 * 1024 * 1024;

    private static void get(String path, OutputStream output, int limit) throws IOException {
        HttpsURLConnection connection = (HttpsURLConnection)new URL(CHANNEL + path).openConnection();
        connection.setInstanceFollowRedirects(false);
        connection.setUseCaches(false);
        connection.setConnectTimeout(6000);
        connection.setReadTimeout(limit == LIMIT ? 30000 : 6000);
        try {
            if (connection.getResponseCode() != 200) throw new IOException("Update unavailable");
            try (InputStream input = connection.getInputStream()) {
                byte[] buffer = new byte[65536];
                int n;
                while ((n = input.read(buffer)) != -1) {
                    if ((limit -= n) < 0) throw new IOException("Size limit");
                    output.write(buffer, 0, n);
                }
            }
        } finally {
            connection.disconnect();
        }
    }

    static String[] verify(String text) throws GeneralSecurityException {
        String[] lines = text.trim().split("\\r?\\n");
        if (lines.length != 2 || !lines[0].matches("montick-ppsspp-v1\\|[1-9][0-9]{0,8}\\|[0-9a-f]{64}\\|[0-9a-f]{64}"))
            throw new SignatureException();
        BigInteger modulus = new BigInteger(1, Base64.decode(BuildConfig.MONTICK_MODULUS, Base64.DEFAULT));
        Signature signature = Signature.getInstance("SHA256withRSA");
        signature.initVerify(KeyFactory.getInstance("RSA").generatePublic(new RSAPublicKeySpec(modulus, BigInteger.valueOf(65537))));
        signature.update(lines[0].getBytes(StandardCharsets.US_ASCII));
        if (!signature.verify(Base64.decode(lines[1], Base64.DEFAULT))) throw new SignatureException();
        return lines[0].split("\\|");
    }

    static void check(PpssppActivity activity) {
        if (!checked.compareAndSet(false,true)) return;
        new Thread(() -> {
            try {
                ByteArrayOutputStream out = new ByteArrayOutputStream();
                get("latest.txt?t=" + System.currentTimeMillis()/1000, out, 4096);
                String[] release = verify(out.toString("US-ASCII"));
                if (Integer.parseInt(release[1]) <= BuildConfig.MONTICK_REVISION) return;
                activity.runOnUiThread(() -> {
                    if (activity.isFinishing() || activity.isDestroyed() || !activity.hasWindowFocus()) {
                        checked.set(false);
                        return;
                    }
                    new AlertDialog.Builder(activity)
                        .setTitle("Montick Infra r" + release[1])
                        .setMessage("Hay una actualización disponible. Android te pedirá confirmar la instalación. Guarda tu partida antes de continuar.")
                        .setNegativeButton("Más tarde", null)
                        .setPositiveButton("Descargar", (dialog, which) -> download(activity, release))
                        .show();
                });
            } catch (Exception ignored) {
                // Missing channel or offline: keep the emulator usable.
            }
        }, "MontickCheck").start();
    }

    private static void download(PpssppActivity activity, String[] release) {
        Toast.makeText(activity, "Descargando actualización…", Toast.LENGTH_SHORT).show();
        new Thread(() -> {
            File apk = new File(activity.getCacheDir(), "montick-update-" + release[1] + ".apk");
            try {
                MessageDigest sha = MessageDigest.getInstance("SHA-256");
                try (OutputStream out = new DigestOutputStream(new FileOutputStream(apk), sha)) {
                    get(release[1]+"/android-arm64.apk", out, LIMIT);
                }
                if (!new BigInteger(1,sha.digest()).equals(new BigInteger(release[3],16))) throw new SignatureException();
                Uri uri = FileProvider.getUriForFile(activity, activity.getPackageName()+".fileprovider", apk);
                Intent install = new Intent(Intent.ACTION_VIEW).setDataAndType(uri,"application/vnd.android.package-archive")
                    .addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION);
                activity.runOnUiThread(() -> {
                    if (activity.isFinishing() || activity.isDestroyed()) return;
                    try { activity.startActivity(install); }
                    catch (RuntimeException ex) { failed(activity); }
                });
            } catch (Exception ex) {
                apk.delete();
                activity.runOnUiThread(() -> failed(activity));
            }
        }, "MontickDownload").start();
    }

    private static void failed(PpssppActivity activity) {
        Toast.makeText(activity, "No se pudo actualizar Montick Infra. Vuelve a intentarlo al reiniciar.", Toast.LENGTH_LONG).show();
    }
}
