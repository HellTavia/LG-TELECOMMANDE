package fr.telecommande.lg;

import android.content.SharedPreferences;
import android.os.Handler;
import android.os.Looper;
import java.net.DatagramPacket;
import java.net.DatagramSocket;
import java.net.Inet4Address;
import java.net.InetAddress;
import java.net.InetSocketAddress;
import java.net.NetworkInterface;
import java.net.Socket;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.Collections;
import java.util.HashSet;
import java.util.List;
import java.util.Map;
import java.util.Set;
import java.util.concurrent.ConcurrentHashMap;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;
import java.util.concurrent.TimeUnit;
import java.util.concurrent.atomic.AtomicInteger;
import java.util.function.Consumer;
import org.json.JSONArray;
import org.json.JSONException;
import org.json.JSONObject;

/**
 * Dialogue avec une télé LG webOS. Deux connexions : la principale (commandes ssap://) et
 * celle du pointeur (touches et souris), dont la télé donne l'adresse.
 */
public class Tele {
    public interface Etat {
        void change(String texte, boolean connecte);
    }

    public interface Suite {
        void ok(JSONObject reponse);
    }

    /** Une appli ou une prise de la télé : son nom affiché et son identifiant webOS. */
    public static class Appli {
        public final String nom;
        public final String id;

        public Appli(String nom, String id) {
            this.nom = nom.isEmpty() ? id : nom;
            this.id = id;
        }
    }

    private static final String LISTE_APPLIS = "ssap://com.webos.applicationManager/listLaunchPoints";
    private static final int[] DELAIS = {2, 5, 10};

    private final SharedPreferences p;
    private final Etat etat;
    private final Consumer<List<Appli>> listeRecue;
    private final Handler ui = new Handler(Looper.getMainLooper());
    private final ExecutorService envoi = Executors.newSingleThreadExecutor();
    private final Map<String, Suite> attente = new ConcurrentHashMap<>();
    private volatile WsClient ws;
    private volatile WsClient ptr;
    private volatile boolean encours;
    /** Change à chaque (dé)connexion : ce qui vient d'une ancienne session est ignoré. */
    private volatile int session;
    private final AtomicInteger n = new AtomicInteger();
    private int essais;
    private List<Appli> applis = new ArrayList<>();
    private List<Appli> prises = new ArrayList<>();

    /** @param listeRecue reçoit les applis et les prises annoncées par la télé, à chaque changement */
    public Tele(SharedPreferences prefs, Etat etat, Consumer<List<Appli>> listeRecue) {
        this.p = prefs;
        this.etat = etat;
        this.listeRecue = listeRecue;
    }

    public String ip() {
        return p.getString("ip", "");
    }

    public String mac() {
        return p.getString("mac", "");
    }

    public boolean pret() {
        return ws != null && ptr != null;
    }

    private void dire(int s, String texte, boolean connecte) {
        ui.post(() -> {
            if (s == session) etat.change(texte, connecte);
        });
    }

    // ---- Connexion

    public synchronized void connecter() {
        if (encours) return;
        couper();
        int s = session;
        if (ip().isEmpty()) {
            dire(s, "Indique l'adresse de la télé dans Réglages", false);
            return;
        }
        encours = true;
        dire(s, "Connexion à la télé…", false);
        new Thread(() -> ouvrir(s), "tele-connexion").start();
    }

    /**
     * Port 3001 chiffré d'abord : c'est celui des télés récentes. Les plus anciennes n'ont que
     * le port 3000, non chiffré. On n'y revient jamais pour une télé déjà jumelée en chiffré.
     */
    private WsClient joindre() throws Exception {
        String empreinte = p.getString("empreinte", null);
        try {
            return new WsClient("wss://" + ip() + ":3001", empreinte);
        } catch (Exception e) {
            if (empreinte != null) throw e;
        }
        return new WsClient("ws://" + ip() + ":3000", null);
    }

    private void ouvrir(int s) {
        WsClient c = null;
        try {
            c = joindre();
            if (s != session) {
                c.fermer();
                return;
            }
            ws = c;
            WsClient client = c;
            c.ecouter(new WsClient.Ecoute() {
                @Override
                public void message(String texte) {
                    try {
                        recu(s, client, new JSONObject(texte));
                    } catch (JSONException e) {
                        // message illisible : ignoré
                    }
                }

                @Override
                public void fermee(String raison) {
                    perdu(s, raison);
                }
            });
            JSONObject demande = new JSONObject()
                    .put("forcePairing", false)
                    .put("pairingType", "PROMPT")
                    .put("manifest", new JSONObject()
                            .put("manifestVersion", 1)
                            .put("appVersion", "1.0")
                            .put("permissions", new JSONArray(Arrays.asList(
                                    "LAUNCH", "CONTROL_INPUT_TEXT", "CONTROL_MOUSE_AND_KEYBOARD",
                                    "READ_INSTALLED_APPS", "READ_RUNNING_APPS", "READ_INPUT_DEVICE_LIST"))));
            String cle = p.getString("cle", null);
            if (cle != null) demande.put("client-key", cle);
            else dire(s, "Accepte la demande sur la télé (Oui)", false);
            c.envoyer(new JSONObject().put("type", "register").put("id", "reg").put("payload", demande).toString());
        } catch (Exception e) {
            if (c != null) c.fermer();
            Throwable cause = e;
            while (cause.getCause() != null) cause = cause.getCause();
            perdu(s, String.valueOf(cause.getMessage()).contains("enregistrée")
                    ? "Autre télé que celle enregistrée : voir Réglages, Oublier"
                    : "Télé introuvable : éteinte ou autre Wi-Fi ?");
        } finally {
            if (s == session) encours = false;
        }
    }

    /** Connexion perdue : on réessaie seulement si elle avait déjà marché. */
    private synchronized void perdu(int s, String raison) {
        if (s != session) return;
        boolean reessayer = ptr != null || essais > 0;
        couper(false);
        if (!reessayer || essais >= DELAIS.length) {
            essais = 0;
            dire(s, raison, false);
            return;
        }
        int delai = DELAIS[essais++];
        dire(s, raison + ", nouvel essai dans " + delai + " s", false);
        ui.postDelayed(() -> {
            if (s == session) reconnecter();
        }, delai * 1000L);
    }

    /** Comme connecter(), en gardant le nombre d'essais. */
    private synchronized void reconnecter() {
        int dejaFaits = essais;
        connecter();
        essais = dejaFaits;
    }

    private void recu(int s, WsClient client, JSONObject m) throws JSONException {
        if (s != session) return;
        String id = m.optString("id");
        String type = m.optString("type");
        JSONObject contenu = m.optJSONObject("payload");
        if (id.equals("reg")) {
            if (type.equals("error")) {
                String erreur = m.optString("error");
                if (erreur.contains("403") || erreur.contains("401")) p.edit().remove("cle").apply();
                perdu(s, "Demande refusée ou expirée");
            } else if (type.equals("registered")) {
                p.edit().putString("cle", contenu.getString("client-key"))
                        .putString("empreinte", client.empreinte).apply();
                demande("ssap://com.webos.service.networkinput/getPointerInputSocket", null,
                        r -> new Thread(() -> ouvrirPointeur(s, r)).start());
            }
            return;
        }
        // Un abonnement (s…) reçoit plusieurs réponses, une demande une seule.
        Suite suite = id.startsWith("s") ? attente.get(id) : attente.remove(id);
        if (suite == null) return;
        if (type.equals("error")) {
            if (!id.startsWith("r")) return;
            dire(s, "La télé a refusé l'action", false);
            ui.postDelayed(() -> {
                if (s == session && pret()) etat.change("Connecté", true);
            }, 3000);
        } else {
            ui.post(() -> {
                if (s == session) suite.ok(contenu == null ? new JSONObject() : contenu);
            });
        }
    }

    private void ouvrirPointeur(int s, JSONObject reponse) {
        try {
            WsClient c = new WsClient(reponse.getString("socketPath"), p.getString("empreinte", null));
            if (s != session) {
                c.fermer();
                return;
            }
            c.ecouter(new WsClient.Ecoute() {
                @Override
                public void message(String texte) {
                }

                @Override
                public void fermee(String raison) {
                    perdu(s, raison);
                }
            });
            synchronized (this) {
                if (s != session || ws == null) {
                    c.fermer();
                    return;
                }
                ptr = c;
                essais = 0;
            }
            dire(s, "Connecté", true);
            lireApplis();
            poster('s', LISTE_APPLIS, null, this::applisRecues);
            poster('d', "ssap://tv/getExternalInputList", null, this::prisesRecues);
        } catch (Exception e) {
            perdu(s, "Commandes indisponibles");
        }
    }

    public void couper() {
        essais = 0;
        couper(true);
    }

    private synchronized void couper(boolean nouvelleSession) {
        if (nouvelleSession) {
            session++;
            encours = false;
        }
        WsClient a = ws;
        WsClient b = ptr;
        ws = null;
        ptr = null;
        attente.clear();
        new Thread(() -> {
            if (a != null) a.fermer();
            if (b != null) b.fermer();
        }).start();
    }

    // ---- Liste des applis : c'est la télé qui la donne

    private void lireApplis() {
        poster('d', LISTE_APPLIS, null, this::applisRecues);
    }

    private void applisRecues(JSONObject r) {
        JSONArray points = r.optJSONArray("launchPoints");
        if (points == null) {
            // Une appli vient d'être installée ou retirée : la télé n'annonce que celle-là.
            lireApplis();
            return;
        }
        applis = lire(points, "title", "id");
        annoncer();
    }

    private void prisesRecues(JSONObject r) {
        prises = lire(r.optJSONArray("devices"), "label", "appId");
        annoncer();
    }

    private static List<Appli> lire(JSONArray a, String nom, String id) {
        List<Appli> r = new ArrayList<>();
        for (int i = 0; a != null && i < a.length(); i++) {
            JSONObject o = a.optJSONObject(i);
            if (o != null) r.add(new Appli(o.optString(nom), o.optString(id)));
        }
        return r;
    }

    private void annoncer() {
        if (applis.isEmpty()) return;
        List<Appli> tout = new ArrayList<>(applis);
        tout.addAll(prises);
        Set<String> vus = new HashSet<>();
        tout.removeIf(a -> a.id.isEmpty() || !vus.add(a.id));
        listeRecue.accept(tout);
    }

    // ---- Commandes

    public void demande(String uri, JSONObject contenu, Suite suite) {
        poster('r', uri, contenu, suite);
    }

    /** @param genre r : demande ; d : demande dont un refus reste discret ; s : abonnement */
    private void poster(char genre, String uri, JSONObject contenu, Suite suite) {
        WsClient c = ws;
        int s = session;
        if (c == null) {
            dire(s, "Télé non connectée", false);
            return;
        }
        String id = genre + "" + n.incrementAndGet();
        if (suite != null) attente.put(id, suite);
        envoi.execute(() -> {
            try {
                c.envoyer(new JSONObject().put("type", genre == 's' ? "subscribe" : "request").put("id", id).put("uri", uri)
                        .put("payload", contenu == null ? new JSONObject() : contenu).toString());
            } catch (Exception e) {
                perdu(s, "Connexion perdue");
            }
        });
    }

    private void pointeur(String texte) {
        WsClient c = ptr;
        int s = session;
        if (c == null) {
            dire(s, "Télé non connectée", false);
            return;
        }
        envoi.execute(() -> {
            try {
                c.envoyer(texte);
            } catch (Exception e) {
                perdu(s, "Connexion perdue");
            }
        });
    }

    public void touche(String nom) {
        pointeur("type:button\nname:" + nom + "\n\n");
    }

    public void clic() {
        pointeur("type:click\n\n");
    }

    public void bouger(int dx, int dy) {
        pointeur("type:move\ndx:" + dx + "\ndy:" + dy + "\ndown:0\n\n");
    }

    public void defiler(int dy) {
        pointeur("type:scroll\ndx:0\ndy:" + dy + "\n\n");
    }

    private static JSONObject o(Object... paires) {
        JSONObject r = new JSONObject();
        try {
            for (int i = 0; i < paires.length; i += 2) r.put((String) paires[i], paires[i + 1]);
        } catch (JSONException e) {
            // impossible : clés constantes
        }
        return r;
    }

    public void texte(String texte, Suite suite) {
        demande("ssap://com.webos.service.ime/insertText", o("text", texte, "replace", 0), suite);
    }

    public void effacer(int combien) {
        demande("ssap://com.webos.service.ime/deleteCharacters", o("count", combien), null);
    }

    public void entree() {
        demande("ssap://com.webos.service.ime/sendEnterKey", null, null);
    }

    public void ouvrir(String appli) {
        demande("ssap://system.launcher/launch", o("id", appli), null);
    }

    // ---- Réseau

    /** Réveille la télé (Wake-on-LAN) : son adresse MAC, répétée 16 fois, à tout le réseau. */
    public void allumer() {
        String mac = mac();
        String ip = ip();
        if (mac.isEmpty() || ip.isEmpty()) return;
        new Thread(() -> {
            try (DatagramSocket s = new DatagramSocket()) {
                byte[] b = new byte[102];
                Arrays.fill(b, 0, 6, (byte) 0xFF);
                for (int i = 6; i < b.length; i++) {
                    b[i] = (byte) Integer.parseInt(mac.substring(i % 6 * 2, i % 6 * 2 + 2), 16);
                }
                s.setBroadcast(true);
                InetAddress tous = InetAddress.getByName(ip.substring(0, ip.lastIndexOf('.')) + ".255");
                for (int i = 0; i < 3; i++) s.send(new DatagramPacket(b, b.length, tous, 9));
            } catch (Exception e) {
                // pas de réseau : la connexion qui suit le dira
            }
        }).start();
    }

    /** Cherche sur le Wi-Fi les appareils qui écoutent sur les ports des télés webOS. */
    public void chercher(Consumer<List<String>> fini) {
        new Thread(() -> {
            List<String> trouvees = Collections.synchronizedList(new ArrayList<>());
            ExecutorService fils = Executors.newFixedThreadPool(48);
            try {
                for (NetworkInterface carte : Collections.list(NetworkInterface.getNetworkInterfaces())) {
                    boolean locale = carte.getName().startsWith("wlan") || carte.getName().startsWith("eth");
                    if (!carte.isUp() || carte.isLoopback() || !locale) continue;
                    for (InetAddress a : Collections.list(carte.getInetAddresses())) {
                        if (!(a instanceof Inet4Address)) continue;
                        String base = a.getHostAddress().substring(0, a.getHostAddress().lastIndexOf('.') + 1);
                        for (int i = 1; i < 255; i++) {
                            String ip = base + i;
                            fils.execute(() -> essayer(ip, trouvees));
                        }
                    }
                }
                fils.shutdown();
                fils.awaitTermination(15, TimeUnit.SECONDS);
            } catch (Exception e) {
                fils.shutdownNow();
            }
            List<String> resultat = new ArrayList<>(trouvees);
            ui.post(() -> fini.accept(resultat));
        }).start();
    }

    private static void essayer(String ip, List<String> trouvees) {
        for (int port : new int[]{3001, 3000}) {
            try (Socket s = new Socket()) {
                s.connect(new InetSocketAddress(ip, port), 900);
                trouvees.add(ip);
                return;
            } catch (Exception e) {
                // rien à cette adresse
            }
        }
    }
}
