package fr.telecommande.lg;

import android.app.Activity;
import android.app.AlertDialog;
import android.content.SharedPreferences;
import android.content.res.ColorStateList;
import android.graphics.Color;
import android.graphics.drawable.GradientDrawable;
import android.graphics.drawable.RippleDrawable;
import android.os.Build;
import android.os.Bundle;
import android.os.Handler;
import android.os.Looper;
import android.text.InputType;
import android.view.Gravity;
import android.view.HapticFeedbackConstants;
import android.view.KeyEvent;
import android.view.MotionEvent;
import android.view.View;
import android.view.accessibility.AccessibilityNodeInfo;
import android.view.inputmethod.EditorInfo;
import android.view.inputmethod.InputMethodManager;
import android.widget.EditText;
import android.widget.FrameLayout;
import android.widget.LinearLayout;
import android.widget.ScrollView;
import android.widget.Space;
import android.widget.TextView;
import android.widget.Toast;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.Collections;
import java.util.List;
import org.json.JSONArray;
import org.json.JSONException;

/** Les quatre écrans : Touches, Clavier, Mes applis, Réglages. */
public class MainActivity extends Activity {
    static final int FOND = 0xFF14171E;
    static final int GRIS = 0xFF343A47;
    static final int CLAIR = 0xFFB9C1D0;
    static final int BLEU = 0xFF265CAA;
    static final int VERT = 0xFF246E42;
    static final int ROUGE = 0xFFA82630;
    static final int CONNECTE = 0xFF7FD6A0;
    static final int PAVE = 0xFF222732;
    static final int TOUCHE_ROUGE = 0xFFBE2830;
    static final int TOUCHE_VERTE = 0xFF1E7D42;
    static final int TOUCHE_JAUNE = 0xFFE8BE28;
    static final int TOUCHE_BLEUE = 0xFF285ABE;

    static final int MP = LinearLayout.LayoutParams.MATCH_PARENT;
    static final int WC = LinearLayout.LayoutParams.WRAP_CONTENT;
    static final int MOT_DE_PASSE = InputType.TYPE_CLASS_TEXT | InputType.TYPE_TEXT_VARIATION_PASSWORD;

    static final String INACTIF = "Renouvellement automatique inactif";

    /** Touches qui se répètent tant qu'on les garde appuyées. */
    static final List<String> REPETEES = Arrays.asList(
            "UP", "DOWN", "LEFT", "RIGHT", "VOLUMEUP", "VOLUMEDOWN", "CHANNELUP", "CHANNELDOWN");

    final Handler h = new Handler(Looper.getMainLooper());
    final List<View> vues = new ArrayList<>();
    final List<TextView> onglets = new ArrayList<>();
    SharedPreferences p;
    Tele tv;
    TextView etat;
    TextView st;
    FrameLayout pages;
    LinearLayout applis;
    /** Dernière liste donnée par la télé, gardée pour l'afficher avant la connexion. */
    List<Tele.Appli> toutes;
    boolean edition;

    // ---- Briques d'interface

    int dp(float v) {
        return Math.round(v * getResources().getDisplayMetrics().density);
    }

    LinearLayout colonne() {
        LinearLayout l = new LinearLayout(this);
        l.setOrientation(LinearLayout.VERTICAL);
        return l;
    }

    TextView texte(String s, int taille, int couleur) {
        TextView t = new TextView(this);
        t.setText(s);
        t.setTextSize(taille);
        t.setTextColor(couleur);
        return t;
    }

    GradientDrawable fond(int couleur, int rayon) {
        GradientDrawable g = new GradientDrawable();
        g.setColor(couleur);
        g.setCornerRadius(dp(rayon));
        return g;
    }

    TextView bouton(String s, int couleur, Runnable action) {
        TextView b = texte(s, 15, couleur == TOUCHE_JAUNE ? Color.BLACK : Color.WHITE);
        b.setGravity(Gravity.CENTER);
        b.setPadding(dp(4), 0, dp(4), 0);
        b.setMinHeight(dp(48));
        b.setMaxLines(2);
        b.setBackground(new RippleDrawable(ColorStateList.valueOf(0x55FFFFFF), fond(couleur, 12), null));
        b.setClickable(true);
        b.setFocusable(true);
        b.setAccessibilityDelegate(new View.AccessibilityDelegate() {
            @Override
            public void onInitializeAccessibilityNodeInfo(View v, AccessibilityNodeInfo info) {
                super.onInitializeAccessibilityNodeInfo(v, info);
                info.setClassName("android.widget.Button");
            }
        });
        b.setOnClickListener(v -> {
            v.performHapticFeedback(HapticFeedbackConstants.VIRTUAL_KEY);
            action.run();
        });
        return b;
    }

    TextView touche(String s, String nom, String description) {
        TextView b = bouton(s, GRIS, () -> tv.touche(nom));
        if (description != null) b.setContentDescription(description);
        if (REPETEES.contains(nom)) {
            Runnable repeter = new Runnable() {
                @Override
                public void run() {
                    if (!b.isPressed()) return;
                    tv.touche(nom);
                    h.postDelayed(this, 160);
                }
            };
            b.setOnLongClickListener(v -> {
                h.post(repeter);
                return true;
            });
        }
        return b;
    }

    /** Une ligne d'éléments de même largeur ; null laisse un trou. */
    void rang(LinearLayout parent, int hauteur, View... elements) {
        LinearLayout ligne = new LinearLayout(this);
        for (View v : elements) {
            LinearLayout.LayoutParams lp = new LinearLayout.LayoutParams(0, dp(hauteur), 1);
            lp.setMargins(dp(4), dp(4), dp(4), dp(4));
            ligne.addView(v == null ? new Space(this) : v, lp);
        }
        parent.addView(ligne, new LinearLayout.LayoutParams(MP, WC));
    }

    void ajouter(LinearLayout parent, View v) {
        LinearLayout.LayoutParams lp = new LinearLayout.LayoutParams(MP, WC);
        lp.setMargins(dp(4), dp(6), dp(4), dp(6));
        parent.addView(v, lp);
    }

    View defil(View v) {
        ScrollView s = new ScrollView(this);
        s.addView(v);
        return s;
    }

    EditText champ(String indice, int type) {
        EditText e = new EditText(this);
        e.setHint(indice);
        e.setHintTextColor(CLAIR);
        e.setTextColor(Color.WHITE);
        e.setInputType(type);
        e.setSingleLine(true);
        e.setMinHeight(dp(48));
        e.setImeOptions(EditorInfo.IME_ACTION_SEND | EditorInfo.IME_FLAG_NO_EXTRACT_UI);
        e.setSaveEnabled(false);
        return e;
    }

    void info(String s) {
        Toast.makeText(this, s, Toast.LENGTH_LONG).show();
    }

    // ---- Écran Touches

    View pageTelecommande() {
        LinearLayout c = colonne();
        rang(c, 48,
                bouton("Allumer", VERT, this::allumer),
                bouton("My Apps", BLEU, () -> tv.touche("MYAPPS")),
                bouton("Éteindre", ROUGE, () -> new AlertDialog.Builder(this)
                        .setMessage("Éteindre la télé ?")
                        .setPositiveButton("Éteindre", (d, i) -> tv.touche("POWER"))
                        .setNegativeButton("Annuler", null)
                        .show()));
        rang(c, 52, touche("Vol +", "VOLUMEUP", "Monter le son"), touche("Muet", "MUTE", null),
                touche("Ch +", "CHANNELUP", "Chaîne suivante"));
        rang(c, 52, touche("Vol −", "VOLUMEDOWN", "Baisser le son"),
                bouton("Guide", GRIS, () -> tv.ouvrir("com.webos.app.tvguide")),
                touche("Ch −", "CHANNELDOWN", "Chaîne précédente"));
        rang(c, 58, touche("Accueil", "HOME", null), touche("▲", "UP", "Haut"),
                touche("Réglages", "MENU", "Réglages de la télé"));
        rang(c, 58, touche("◀\uFE0E", "LEFT", "Gauche"), bouton("OK", BLEU, () -> tv.touche("ENTER")),
                touche("▶\uFE0E", "RIGHT", "Droite"));
        rang(c, 58, touche("Retour", "BACK", null), touche("▼", "DOWN", "Bas"), touche("Quitter", "EXIT", null));
        rang(c, 48,
                bouton("Rouge", TOUCHE_ROUGE, () -> tv.touche("RED")),
                bouton("Vert", TOUCHE_VERTE, () -> tv.touche("GREEN")),
                bouton("Jaune", TOUCHE_JAUNE, () -> tv.touche("YELLOW")),
                bouton("Bleu", TOUCHE_BLEUE, () -> tv.touche("BLUE")));
        rang(c, 48, touche("«", "REWIND", "Retour rapide"), touche("Lire", "PLAY", null),
                touche("Pause", "PAUSE", null), touche("Stop", "STOP", null),
                touche("»", "FASTFORWARD", "Avance rapide"));
        for (int i = 1; i < 10; i += 3) {
            rang(c, 50, touche("" + i, "" + i, null), touche("" + (i + 1), "" + (i + 1), null),
                    touche("" + (i + 2), "" + (i + 2), null));
        }
        rang(c, 50, touche("Liste", "LIST", "Liste des chaînes"), touche("0", "0", null),
                touche("3D", "3D_MODE", null));
        rang(c, 48, touche("Infos", "INFO", null), touche("Sous-titres", "CC", null),
                touche("Menu rapide", "QMENU", null));
        return defil(c);
    }

    void allumer() {
        if (tv.mac().isEmpty()) {
            info("Indique l'adresse MAC de la télé dans Réglages pour pouvoir l'allumer");
            return;
        }
        tv.allumer();
        if (tv.pret()) return;
        info("Réveil envoyé, connexion dans 12 secondes");
        h.postDelayed(tv::connecter, 12000);
    }

    // ---- Écran Clavier

    void ligneTexte(LinearLayout parent, EditText e) {
        Runnable envoyer = () -> {
            String s = e.getText().toString();
            if (s.isEmpty()) return;
            tv.texte(s, r -> {
                e.setText("");
                info("Texte envoyé à la télé");
            });
        };
        e.setOnEditorActionListener((v, action, evenement) -> {
            envoyer.run();
            return true;
        });
        LinearLayout l = new LinearLayout(this);
        l.setGravity(Gravity.CENTER_VERTICAL);
        l.addView(e, new LinearLayout.LayoutParams(0, WC, 1));
        l.addView(bouton("Envoyer", BLEU, envoyer), new LinearLayout.LayoutParams(dp(104), dp(48)));
        ajouter(parent, l);
    }

    View pageClavier() {
        LinearLayout c = colonne();
        ajouter(c, texte("Sélectionne d'abord le champ sur la télé, puis envoie ton texte.", 14, CLAIR));
        ligneTexte(c, champ("Texte", InputType.TYPE_CLASS_TEXT));
        ligneTexte(c, champ("Mot de passe", MOT_DE_PASSE));
        rang(c, 48,
                bouton("Effacer 1", GRIS, () -> tv.effacer(1)),
                bouton("Effacer tout", GRIS, () -> tv.effacer(100)),
                bouton("Valider", GRIS, () -> tv.entree()));
        TextView pave = texte("Pavé tactile\nGlisse : pointeur · Appui : clic · Deux doigts : défiler", 14, CLAIR);
        pave.setGravity(Gravity.CENTER);
        pave.setBackground(fond(PAVE, 16));
        pave.setContentDescription("Pavé tactile");
        pave.setOnTouchListener(new PaveTactile());
        LinearLayout.LayoutParams lp = new LinearLayout.LayoutParams(MP, 0, 1);
        lp.setMargins(dp(4), dp(8), dp(4), dp(4));
        c.addView(pave, lp);
        return c;
    }

    class PaveTactile implements View.OnTouchListener {
        float x;
        float y;
        boolean glisse;
        boolean deuxDoigts;
        long dernier;

        void repere(MotionEvent e) {
            x = e.getX();
            y = e.getY();
        }

        @Override
        public boolean onTouch(View v, MotionEvent e) {
            switch (e.getActionMasked()) {
                case MotionEvent.ACTION_DOWN:
                    repere(e);
                    glisse = false;
                    deuxDoigts = false;
                    break;
                case MotionEvent.ACTION_POINTER_DOWN:
                    repere(e);
                    glisse = true;
                    deuxDoigts = true;
                    break;
                case MotionEvent.ACTION_UP:
                    if (!glisse) {
                        v.performHapticFeedback(HapticFeedbackConstants.VIRTUAL_KEY);
                        tv.clic();
                    }
                    break;
                case MotionEvent.ACTION_MOVE:
                    bouger(e);
                    break;
                default:
                    break;
            }
            return true;
        }

        private void bouger(MotionEvent e) {
            float densite = getResources().getDisplayMetrics().density;
            float dx = (e.getX() - x) / densite;
            float dy = (e.getY() - y) / densite;
            if (e.getEventTime() - dernier < 25) return;
            if (Math.abs(dx) + Math.abs(dy) < (glisse ? 2 : 8)) return;
            // Un doigt vient de se lever : on attend la fin du geste.
            if (deuxDoigts && e.getPointerCount() < 2) return;
            glisse = true;
            dernier = e.getEventTime();
            repere(e);
            if (!tv.pret()) return;
            if (deuxDoigts) tv.defiler(Math.round(dy / 2));
            else tv.bouger(Math.round(dx * 3), Math.round(dy * 3));
        }
    }

    // ---- Écran Mes applis

    List<Tele.Appli> lire(String cle) {
        List<Tele.Appli> r = new ArrayList<>();
        try {
            JSONArray a = new JSONArray(p.getString(cle, "[]"));
            for (int i = 0; i < a.length(); i++) {
                r.add(new Tele.Appli(a.getJSONArray(i).getString(0), a.getJSONArray(i).getString(1)));
            }
        } catch (JSONException e) {
            r.clear();
        }
        return r;
    }

    void garder(String cle, List<Tele.Appli> liste) {
        JSONArray a = new JSONArray();
        for (Tele.Appli x : liste) a.put(new JSONArray(Arrays.asList(x.nom, x.id)));
        p.edit().putString(cle, a.toString()).apply();
        dessiner();
    }

    /** Enregistre les épinglées affichées, sans perdre celles que cette télé n'a pas. */
    void epingler(List<Tele.Appli> haut) {
        List<Tele.Appli> liste = new ArrayList<>(haut);
        for (Tele.Appli f : lire("favoris")) if (trouver(toutes, f.id) == null) liste.add(f);
        garder("favoris", liste);
    }

    static Tele.Appli trouver(List<Tele.Appli> liste, String id) {
        for (Tele.Appli a : liste) if (a.id.equals(id)) return a;
        return null;
    }

    void grille(List<Tele.Appli> liste, int couleur) {
        for (int i = 0; i < liste.size(); i += 2) {
            View[] paire = new View[2];
            for (int j = 0; j < 2 && i + j < liste.size(); j++) {
                Tele.Appli a = liste.get(i + j);
                paire[j] = bouton(a.nom, couleur, () -> tv.ouvrir(a.id));
            }
            rang(applis, 54, paire);
        }
    }

    void petit(LinearLayout parent, String s, String description, Runnable action) {
        TextView b = bouton(s, GRIS, action);
        b.setContentDescription(description);
        LinearLayout.LayoutParams lp = new LinearLayout.LayoutParams(dp(48), dp(48));
        lp.setMargins(dp(3), 0, dp(3), 0);
        parent.addView(b, lp);
    }

    void dessiner() {
        applis.removeAllViews();
        // Les épinglées absentes de cette télé sont gardées en réglage, mais pas affichées.
        List<Tele.Appli> haut = new ArrayList<>();
        for (Tele.Appli f : lire("favoris")) {
            Tele.Appli a = trouver(toutes, f.id);
            if (a != null) haut.add(a);
        }
        List<Tele.Appli> autres = new ArrayList<>(toutes);
        autres.removeAll(haut);
        LinearLayout titre = new LinearLayout(this);
        titre.setGravity(Gravity.CENTER_VERTICAL);
        titre.addView(texte(haut.isEmpty() ? "Applis de la télé" : "Épinglées", 18, Color.WHITE),
                new LinearLayout.LayoutParams(0, WC, 1));
        titre.addView(bouton(edition ? "Terminé" : "Épingler", edition ? BLEU : GRIS, () -> {
            edition = !edition;
            dessiner();
        }), new LinearLayout.LayoutParams(dp(110), dp(48)));
        ajouter(applis, titre);
        if (toutes.isEmpty()) {
            ajouter(applis, texte("Connecte la télé : ses applis s'afficheront ici.", 14, CLAIR));
        } else if (edition) {
            dessinerEdition(haut, autres);
        } else {
            grille(haut, BLEU);
            if (!haut.isEmpty() && !autres.isEmpty()) {
                ajouter(applis, texte("Toutes les autres", 18, Color.WHITE));
            }
            grille(autres, GRIS);
        }
    }

    private void dessinerEdition(List<Tele.Appli> haut, List<Tele.Appli> autres) {
        for (int i = 0; i < haut.size(); i++) {
            int rang = i;
            String nom = haut.get(i).nom;
            LinearLayout l = new LinearLayout(this);
            l.setGravity(Gravity.CENTER_VERTICAL);
            l.addView(texte(nom, 16, Color.WHITE), new LinearLayout.LayoutParams(0, WC, 1));
            petit(l, "▲", "Monter " + nom, () -> echanger(haut, rang, rang - 1));
            petit(l, "▼", "Descendre " + nom, () -> echanger(haut, rang, rang + 1));
            petit(l, "✕", "Ne plus épingler " + nom, () -> {
                haut.remove(rang);
                epingler(haut);
            });
            ajouter(applis, l);
        }
        ajouter(applis, texte("Appuie sur une appli pour l'épingler en haut", 14, CLAIR));
        for (Tele.Appli a : autres) {
            ajouter(applis, bouton("+ " + a.nom, GRIS, () -> {
                haut.add(a);
                epingler(haut);
            }));
        }
    }

    private void echanger(List<Tele.Appli> liste, int i, int j) {
        if (j < 0 || j >= liste.size()) return;
        Collections.swap(liste, i, j);
        epingler(liste);
    }

    // ---- Écran Réglages

    View pageReglages() {
        LinearLayout c = colonne();
        ajouter(c, texte("Connexion", 18, Color.WHITE));
        EditText ip = champ("Adresse de la télé, par exemple 192.168.1.20", InputType.TYPE_CLASS_PHONE);
        ip.setText(tv.ip());
        ajouter(c, ip);
        EditText mac = champ("Adresse MAC, pour allumer la télé (facultatif)", InputType.TYPE_CLASS_TEXT
                | InputType.TYPE_TEXT_FLAG_CAP_CHARACTERS | InputType.TYPE_TEXT_FLAG_NO_SUGGESTIONS);
        mac.setText(tv.mac());
        ajouter(c, mac);
        Runnable connecter = () -> connecter(ip, mac);
        rang(c, 48, bouton("Connecter", BLEU, connecter), bouton("Rechercher", GRIS, () -> {
            info("Recherche sur le Wi-Fi…");
            tv.chercher(liste -> choisir(liste, ip, connecter));
        }));
        ajouter(c, bouton("Oublier cette télé", GRIS, () -> new AlertDialog.Builder(this)
                .setMessage("Oublier cette télé ? Il faudra accepter une nouvelle demande à l'écran.")
                .setPositiveButton("Oublier", (d, i) -> {
                    tv.couper();
                    p.edit().remove("cle").remove("empreinte").apply();
                    toutes = new ArrayList<>();
                    garder("applis", toutes);
                    etat("Télé oubliée", false);
                })
                .setNegativeButton("Annuler", null)
                .show()));

        ajouter(c, texte("Mode développeur", 18, Color.WHITE));
        ajouter(c, texte("Avec le jeton de session de la télé, l'appli prolonge les 1000 h chaque jour "
                + "auprès de LG, même quand elle est fermée.", 14, CLAIR));
        st = texte(p.getString("renouvellement", INACTIF), 14, Color.WHITE);
        EditText jeton = champ(p.contains("jeton") ? "Jeton enregistré (coller pour remplacer)"
                : "Jeton de session", MOT_DE_PASSE);
        ajouter(c, jeton);
        rang(c, 48, bouton("Activer", BLEU, () -> activer(jeton)), bouton("Désactiver", GRIS, () -> {
            RenewJob.programmer(this, false);
            p.edit().remove("jeton").remove("renouvellement").apply();
            jeton.setHint("Jeton de session");
            st.setText(INACTIF);
        }));
        ajouter(c, st);
        ajouter(c, bouton("Ouvrir Developer Mode sur la télé", GRIS, () -> tv.ouvrir("com.palmdts.devmode")));
        return defil(c);
    }

    void connecter(EditText champIp, EditText champMac) {
        String ip = champIp.getText().toString().trim();
        String mac = champMac.getText().toString().replaceAll("[:\\-\\s]", "").toUpperCase();
        if (!ip.matches("(\\d{1,3}\\.){3}\\d{1,3}")) {
            info("Adresse invalide, par exemple 192.168.1.20");
        } else if (!mac.matches("([0-9A-F]{12})?")) {
            info("Adresse MAC invalide, par exemple AA:BB:CC:DD:EE:FF");
        } else {
            p.edit().putString("ip", ip).putString("mac", mac).apply();
            tv.connecter();
        }
    }

    void choisir(List<String> liste, EditText champIp, Runnable connecter) {
        if (isFinishing()) return;
        if (liste.isEmpty()) {
            info("Aucune télé webOS trouvée");
            return;
        }
        String[] choix = liste.toArray(new String[0]);
        new AlertDialog.Builder(this).setTitle("Choisis la télé").setItems(choix, (d, i) -> {
            champIp.setText(choix[i]);
            connecter.run();
        }).show();
    }

    void activer(EditText champJeton) {
        String jeton = champJeton.getText().toString().trim();
        if (jeton.isEmpty() && !p.contains("jeton")) {
            info("Colle d'abord le jeton");
            return;
        }
        if (!jeton.isEmpty()) {
            if (!jeton.matches("[0-9a-zA-Z]+")) {
                info("Ce jeton contient des caractères inattendus");
                return;
            }
            p.edit().putString("jeton", jeton).apply();
        }
        champJeton.setText("");
        champJeton.setHint("Jeton enregistré (coller pour remplacer)");
        RenewJob.programmer(this, true);
        if (Build.VERSION.SDK_INT >= 33) {
            requestPermissions(new String[]{"android.permission.POST_NOTIFICATIONS"}, 1);
        }
        st.setText("Contact de LG…");
        new Thread(() -> {
            String resultat;
            try {
                resultat = RenewJob.renouveler(this);
            } catch (Exception e) {
                resultat = "LG ne répond pas, nouvel essai automatique plus tard";
            }
            String s = resultat;
            h.post(() -> st.setText(s));
        }).start();
    }

    // ---- Vie de l'écran

    void etat(String s, boolean connecte) {
        etat.setText(s);
        etat.setTextColor(connecte ? CONNECTE : CLAIR);
    }

    void aller(int page) {
        getSystemService(InputMethodManager.class).hideSoftInputFromWindow(pages.getWindowToken(), 0);
        for (int i = 0; i < vues.size(); i++) {
            boolean choisi = i == page;
            vues.get(i).setVisibility(choisi ? View.VISIBLE : View.GONE);
            onglets.get(i).setTextColor(choisi ? Color.WHITE : CLAIR);
            onglets.get(i).setBackgroundColor(choisi ? GRIS : FOND);
            onglets.get(i).setSelected(choisi);
        }
    }

    @Override
    protected void onCreate(Bundle b) {
        super.onCreate(b);
        p = RenewJob.prefs(this);
        toutes = lire("applis");
        tv = new Tele(p, this::etat, liste -> {
            toutes = liste;
            garder("applis", liste);
        });

        LinearLayout racine = colonne();
        racine.setBackgroundColor(FOND);
        racine.setPadding(dp(8), dp(4), dp(8), 0);

        LinearLayout haut = new LinearLayout(this);
        haut.setGravity(Gravity.CENTER_VERTICAL);
        etat = texte("", 15, CLAIR);
        etat.setPadding(dp(6), 0, dp(6), 0);
        etat.setAccessibilityLiveRegion(View.ACCESSIBILITY_LIVE_REGION_POLITE);
        haut.addView(etat, new LinearLayout.LayoutParams(0, WC, 1));
        haut.addView(bouton("Reconnecter", GRIS, () -> tv.connecter()),
                new LinearLayout.LayoutParams(dp(120), dp(48)));
        racine.addView(haut, new LinearLayout.LayoutParams(MP, dp(56)));

        pages = new FrameLayout(this);
        applis = colonne();
        dessiner();
        vues.add(pageTelecommande());
        vues.add(pageClavier());
        vues.add(defil(applis));
        vues.add(pageReglages());
        for (View v : vues) pages.addView(v, new FrameLayout.LayoutParams(MP, MP));
        racine.addView(pages, new LinearLayout.LayoutParams(MP, 0, 1));

        LinearLayout bas = new LinearLayout(this);
        String[] noms = {"Touches", "Clavier", "Mes applis", "Réglages"};
        for (int i = 0; i < noms.length; i++) {
            int page = i;
            TextView t = texte(noms[i], 14, CLAIR);
            t.setGravity(Gravity.CENTER);
            t.setOnClickListener(v -> aller(page));
            onglets.add(t);
            bas.addView(t, new LinearLayout.LayoutParams(0, dp(54), 1));
        }
        racine.addView(bas);
        setContentView(racine);
        aller(tv.ip().isEmpty() ? 3 : 0);
    }

    @Override
    protected void onStart() {
        super.onStart();
        if (!tv.pret()) tv.connecter();
        st.setText(p.getString("renouvellement", INACTIF));
        if (!RenewJob.enRetard(this)) return;
        new Thread(() -> {
            try {
                String s = RenewJob.renouveler(getApplicationContext());
                h.post(() -> {
                    st.setText(s);
                    if (!p.getBoolean("renouvOk", true)) {
                        info("Mode développeur : LG refuse le jeton, voir Réglages");
                    }
                });
            } catch (Exception e) {
                // la tâche quotidienne réessaiera
            }
        }).start();
    }

    @Override
    protected void onStop() {
        super.onStop();
        h.removeCallbacksAndMessages(null);
        tv.couper();
        etat.setText("");
    }

    /** Les boutons de volume du téléphone règlent le son de la télé. */
    @Override
    public boolean onKeyDown(int code, KeyEvent e) {
        boolean volume = code == KeyEvent.KEYCODE_VOLUME_UP || code == KeyEvent.KEYCODE_VOLUME_DOWN;
        if (!volume || !tv.pret()) return super.onKeyDown(code, e);
        tv.touche(code == KeyEvent.KEYCODE_VOLUME_UP ? "VOLUMEUP" : "VOLUMEDOWN");
        return true;
    }

    @Override
    public boolean onKeyUp(int code, KeyEvent e) {
        boolean volume = code == KeyEvent.KEYCODE_VOLUME_UP || code == KeyEvent.KEYCODE_VOLUME_DOWN;
        return volume && tv.pret() || super.onKeyUp(code, e);
    }
}
