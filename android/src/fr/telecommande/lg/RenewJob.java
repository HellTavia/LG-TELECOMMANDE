package fr.telecommande.lg;

import android.app.Notification;
import android.app.NotificationChannel;
import android.app.NotificationManager;
import android.app.PendingIntent;
import android.app.job.JobInfo;
import android.app.job.JobParameters;
import android.app.job.JobScheduler;
import android.app.job.JobService;
import android.content.ComponentName;
import android.content.Context;
import android.content.Intent;
import android.content.SharedPreferences;
import java.io.ByteArrayOutputStream;
import java.io.IOException;
import java.io.InputStream;
import java.net.HttpURLConnection;
import java.net.URL;
import java.net.URLEncoder;
import java.text.DateFormat;
import java.util.Date;
import org.json.JSONObject;

/** Prolonge chaque jour, auprès de LG, la session « Developer Mode » de la télé. */
public class RenewJob extends JobService {
    private static final int ID = 41;
    private static final long JOUR = 24 * 3600_000L;
    private static final long RETARD = 20 * 3600_000L;

    static SharedPreferences prefs(Context c) {
        return c.getSharedPreferences("tele", Context.MODE_PRIVATE);
    }

    static void programmer(Context c, boolean actif) {
        JobScheduler js = c.getSystemService(JobScheduler.class);
        if (!actif) {
            js.cancel(ID);
            return;
        }
        js.schedule(new JobInfo.Builder(ID, new ComponentName(c, RenewJob.class))
                .setPeriodic(JOUR)
                .setPersisted(true)
                .setRequiredNetworkType(JobInfo.NETWORK_TYPE_ANY)
                .build());
    }

    static boolean enRetard(Context c) {
        if (prefs(c).getString("jeton", "").isEmpty()) return false;
        if (c.getSystemService(JobScheduler.class).getPendingJob(ID) == null) programmer(c, true);
        return Math.abs(System.currentTimeMillis() - prefs(c).getLong("renouvLe", 0)) > RETARD;
    }

    private static JSONObject appel(String action, String jeton) throws Exception {
        HttpURLConnection h = (HttpURLConnection) new URL("https://developer.lge.com/secure/" + action
                + "DevModeSession.dev?sessionToken=" + URLEncoder.encode(jeton, "UTF-8")).openConnection();
        h.setConnectTimeout(15000);
        h.setReadTimeout(15000);
        try {
            if (h.getResponseCode() != 200) throw new IOException("HTTP " + h.getResponseCode());
            ByteArrayOutputStream b = new ByteArrayOutputStream();
            byte[] morceau = new byte[2048];
            InputStream in = h.getInputStream();
            int lu;
            while ((lu = in.read(morceau)) > 0 && b.size() < 20000) b.write(morceau, 0, lu);
            return new JSONObject(b.toString("UTF-8"));
        } finally {
            h.disconnect();
        }
    }

    /** À appeler hors du fil principal. Renvoie la phrase à afficher. */
    static String renouveler(Context c) throws Exception {
        String jeton = prefs(c).getString("jeton", "");
        if (jeton.isEmpty()) return "Aucun jeton enregistré";
        boolean ok = "success".equals(appel("Reset", jeton).optString("result"));
        String reste = "";
        if (ok) {
            try {
                JSONObject r = appel("Check", jeton);
                if ("success".equals(r.optString("result"))) reste = r.optString("errorMsg");
            } catch (Exception e) {
                // la prolongation a réussi, seul le temps restant est inconnu
            }
        }
        String date = DateFormat.getDateTimeInstance(DateFormat.SHORT, DateFormat.SHORT).format(new Date());
        String texte = !ok ? "Échec le " + date + " : LG refuse ce jeton"
                : "Prolongé le " + date + (reste.isEmpty() ? "" : "\nTemps restant annoncé par LG : " + reste);
        SharedPreferences.Editor e = prefs(c).edit().putString("renouvellement", texte).putBoolean("renouvOk", ok);
        if (ok) e.putLong("renouvLe", System.currentTimeMillis());
        e.apply();
        return texte;
    }

    @Override
    public boolean onStartJob(JobParameters params) {
        new Thread(() -> {
            boolean reessayer = false;
            try {
                renouveler(this);
                if (!prefs(this).getBoolean("renouvOk", true)) prevenir();
            } catch (Exception e) {
                reessayer = true;
            }
            jobFinished(params, reessayer);
        }).start();
        return true;
    }

    @Override
    public boolean onStopJob(JobParameters params) {
        return true;
    }

    private void prevenir() {
        NotificationManager nm = getSystemService(NotificationManager.class);
        nm.createNotificationChannel(new NotificationChannel("dev", "Mode développeur",
                NotificationManager.IMPORTANCE_DEFAULT));
        nm.notify(1, new Notification.Builder(this, "dev")
                .setSmallIcon(android.R.drawable.stat_notify_error)
                .setContentTitle("Mode développeur à prolonger")
                .setContentText("Le renouvellement automatique a échoué. Ouvre Developer Mode sur la télé.")
                .setAutoCancel(true)
                .setContentIntent(PendingIntent.getActivity(this, 0,
                        new Intent(this, MainActivity.class), PendingIntent.FLAG_IMMUTABLE))
                .build());
    }
}
