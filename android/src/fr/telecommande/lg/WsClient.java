package fr.telecommande.lg;

import java.io.BufferedInputStream;
import java.io.ByteArrayOutputStream;
import java.io.DataInputStream;
import java.io.IOException;
import java.io.OutputStream;
import java.net.InetSocketAddress;
import java.net.Socket;
import java.net.URI;
import java.nio.charset.StandardCharsets;
import java.security.MessageDigest;
import java.security.NoSuchAlgorithmException;
import java.security.SecureRandom;
import java.security.cert.CertificateException;
import java.security.cert.X509Certificate;
import java.util.ArrayList;
import java.util.Base64;
import java.util.List;
import javax.net.ssl.SSLContext;
import javax.net.ssl.SSLSocket;
import javax.net.ssl.TrustManager;
import javax.net.ssl.X509TrustManager;

/** Petit client WebSocket, sans bibliothèque, qui mémorise le certificat de la télé. */
public class WsClient {
    public interface Ecoute {
        void message(String texte);
        void fermee(String raison);
    }

    private final SecureRandom alea = new SecureRandom();
    private final Socket socket;
    private final DataInputStream in;
    private final OutputStream out;
    private volatile boolean ferme;

    /** SHA-256 du certificat présenté par la télé. */
    public String empreinte;

    /** @param attendue empreinte enregistrée au premier jumelage, ou null */
    public WsClient(String adresse, String attendue) throws Exception {
        URI uri = new URI(adresse);
        boolean chiffre = "wss".equals(uri.getScheme());
        int port = uri.getPort() > 0 ? uri.getPort() : chiffre ? 3001 : 3000;
        Socket s = new Socket();
        try {
            s.connect(new InetSocketAddress(uri.getHost(), port), 5000);
            s.setTcpNoDelay(true);
            s.setSoTimeout(8000);
            if (chiffre) s = chiffrer(s, uri.getHost(), port, attendue);
            socket = s;
            in = new DataInputStream(new BufferedInputStream(s.getInputStream()));
            out = s.getOutputStream();
            ouvrir(uri, port);
            s.setSoTimeout(0);
        } catch (Exception e) {
            s.close();
            throw e;
        }
    }

    /**
     * La télé présente un certificat auto-signé : aucune autorité ne peut le valider.
     * On accepte donc celui du premier jumelage, puis on refuse tout autre certificat.
     */
    private SSLSocket chiffrer(Socket s, String hote, int port, String attendue) throws Exception {
        X509TrustManager confiance = new X509TrustManager() {
            @Override
            public void checkClientTrusted(X509Certificate[] chaine, String type) throws CertificateException {
                throw new CertificateException();
            }

            @Override
            public void checkServerTrusted(X509Certificate[] chaine, String type) throws CertificateException {
                try {
                    StringBuilder sb = new StringBuilder();
                    for (byte b : MessageDigest.getInstance("SHA-256").digest(chaine[0].getEncoded())) {
                        sb.append(String.format("%02x", b));
                    }
                    empreinte = sb.toString();
                } catch (NoSuchAlgorithmException e) {
                    throw new CertificateException(e);
                }
                if (attendue != null && !attendue.equals(empreinte)) {
                    throw new CertificateException("Ce n'est pas la télé enregistrée");
                }
            }

            @Override
            public X509Certificate[] getAcceptedIssuers() {
                return new X509Certificate[0];
            }
        };
        SSLContext contexte = SSLContext.getInstance("TLS");
        contexte.init(null, new TrustManager[]{confiance}, null);
        SSLSocket ssl = (SSLSocket) contexte.getSocketFactory().createSocket(s, hote, port, true);
        ssl.setEnabledProtocols(new String[]{"TLSv1.2"});
        // Les anciennes télés webOS ne connaissent que des suites RSA simples.
        List<String> suites = new ArrayList<>();
        for (String suite : ssl.getSupportedCipherSuites()) {
            if (suite.equals("TLS_RSA_WITH_AES_256_GCM_SHA384")
                    || suite.equals("TLS_RSA_WITH_AES_128_GCM_SHA256")
                    || suite.startsWith("TLS_ECDHE_RSA_WITH_AES")) {
                suites.add(suite);
            }
        }
        ssl.setEnabledCipherSuites(suites.toArray(new String[0]));
        ssl.startHandshake();
        return ssl;
    }

    private void ouvrir(URI uri, int port) throws IOException {
        byte[] cle = new byte[16];
        alea.nextBytes(cle);
        String chemin = uri.getRawPath() == null || uri.getRawPath().isEmpty() ? "/" : uri.getRawPath();
        out.write(("GET " + chemin + " HTTP/1.1\r\n"
                + "Host: " + uri.getHost() + ":" + port + "\r\n"
                + "Upgrade: websocket\r\n"
                + "Connection: Upgrade\r\n"
                + "Sec-WebSocket-Key: " + Base64.getEncoder().encodeToString(cle) + "\r\n"
                + "Sec-WebSocket-Version: 13\r\n\r\n").getBytes(StandardCharsets.US_ASCII));
        out.flush();
        if (!ligne().contains(" 101")) throw new IOException("Réponse inattendue de la télé");
        while (!ligne().isEmpty()) {
            // en-têtes ignorés
        }
    }

    private String ligne() throws IOException {
        StringBuilder sb = new StringBuilder();
        while (true) {
            int c = in.read();
            if (c == '\n') return sb.toString();
            if (c < 0 || sb.length() > 8192) throw new IOException("Connexion interrompue");
            if (c != '\r') sb.append((char) c);
        }
    }

    public void ecouter(Ecoute ecoute) {
        Thread fil = new Thread(() -> lire(ecoute), "tele-lecture");
        fil.setDaemon(true);
        fil.start();
    }

    private void lire(Ecoute ecoute) {
        String raison = "Connexion perdue";
        try {
            ByteArrayOutputStream message = new ByteArrayOutputStream();
            while (true) {
                int entete = in.readUnsignedByte();
                int taille = in.readUnsignedByte();
                int code = entete & 15;
                long n = taille & 127;
                if (n == 126) n = in.readUnsignedShort();
                else if (n == 127) n = in.readLong();
                if ((taille & 128) != 0 || n < 0 || n > 8_000_000) throw new IOException("Message invalide");
                byte[] contenu = new byte[(int) n];
                in.readFully(contenu);
                if (code == 8) {
                    raison = "Connexion fermée";
                    break;
                }
                if (code == 9) {
                    trame(10, contenu); // ping → pong
                } else if (code != 10) {
                    message.write(contenu);
                    if ((entete & 128) != 0) {
                        String texte = new String(message.toByteArray(), StandardCharsets.UTF_8);
                        message.reset();
                        ecoute.message(texte);
                    }
                }
            }
        } catch (Exception e) {
            // raison par défaut
        }
        boolean voulu = ferme;
        fermer();
        if (!voulu) ecoute.fermee(raison);
    }

    public void envoyer(String texte) throws IOException {
        trame(1, texte.getBytes(StandardCharsets.UTF_8));
    }

    private synchronized void trame(int code, byte[] contenu) throws IOException {
        ByteArrayOutputStream t = new ByteArrayOutputStream();
        t.write(code | 128);
        if (contenu.length < 126) {
            t.write(contenu.length | 128);
        } else if (contenu.length < 65536) {
            t.write(126 | 128);
            t.write(contenu.length >> 8);
            t.write(contenu.length);
        } else {
            throw new IOException("Texte trop long");
        }
        byte[] masque = new byte[4];
        alea.nextBytes(masque);
        t.write(masque, 0, 4);
        for (int i = 0; i < contenu.length; i++) t.write(contenu[i] ^ masque[i & 3]);
        out.write(t.toByteArray());
        out.flush();
    }

    public void fermer() {
        ferme = true;
        try {
            socket.close();
        } catch (IOException e) {
            // déjà fermé
        }
    }
}
