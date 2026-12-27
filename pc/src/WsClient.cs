using System;
using System.IO;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading;

namespace TelecommandeLG
{
    /// <summary>Petit client WebSocket, sans bibliothèque, qui mémorise le certificat de la télé.</summary>
    class WsClient
    {
        readonly RandomNumberGenerator alea = RandomNumberGenerator.Create();
        readonly TcpClient tcp;
        readonly Stream flux;
        readonly Stream lecture;
        readonly object verrou = new object();
        volatile bool ferme;

        /// <summary>SHA-256 du certificat présenté par la télé, ou null sans chiffrement.</summary>
        public string Empreinte { get; private set; }

        /// <param name="attendue">empreinte enregistrée au premier jumelage, ou null</param>
        public WsClient(string adresse, string attendue)
        {
            Uri uri = new Uri(adresse);
            bool chiffre = uri.Scheme == "wss";
            int port = uri.Port > 0 && !uri.IsDefaultPort ? uri.Port : chiffre ? 3001 : 3000;
            tcp = new TcpClient();
            try
            {
                IAsyncResult essai = tcp.BeginConnect(uri.Host, port, null, null);
                if (!essai.AsyncWaitHandle.WaitOne(5000)) throw new IOException("Pas de réponse");
                tcp.EndConnect(essai);
                tcp.NoDelay = true;
                tcp.ReceiveTimeout = 8000;
                tcp.SendTimeout = 8000;
                flux = chiffre ? Chiffrer(uri.Host, attendue) : tcp.GetStream();
                lecture = new BufferedStream(flux, 8192);
                Ouvrir(uri, port);
                tcp.ReceiveTimeout = 0;
            }
            catch
            {
                tcp.Close();
                throw;
            }
        }

        /// <summary>
        /// La télé présente un certificat auto-signé : aucune autorité ne peut le valider.
        /// On accepte donc celui du premier jumelage, puis on refuse tout autre certificat.
        /// </summary>
        Stream Chiffrer(string hote, string attendue)
        {
            bool autreTele = false;
            SslStream ssl = new SslStream(tcp.GetStream(), false, delegate(object o, X509Certificate certificat,
                X509Chain chaine, SslPolicyErrors erreurs)
            {
                if (certificat == null) return false;
                using (SHA256 sha = SHA256.Create())
                {
                    Empreinte = BitConverter.ToString(sha.ComputeHash(certificat.GetRawCertData()))
                        .Replace("-", "").ToLowerInvariant();
                }
                autreTele = attendue != null && attendue != Empreinte;
                return !autreTele;
            });
            try
            {
                ssl.AuthenticateAsClient(hote, null, SslProtocols.Tls12, false);
            }
            catch (Exception)
            {
                if (autreTele) throw new AutreTeleException();
                throw;
            }
            return ssl;
        }

        void Ouvrir(Uri uri, int port)
        {
            byte[] cle = new byte[16];
            alea.GetBytes(cle);
            byte[] demande = Encoding.ASCII.GetBytes("GET " + uri.PathAndQuery + " HTTP/1.1\r\n"
                + "Host: " + uri.Host + ":" + port + "\r\n"
                + "Upgrade: websocket\r\n"
                + "Connection: Upgrade\r\n"
                + "Sec-WebSocket-Key: " + Convert.ToBase64String(cle) + "\r\n"
                + "Sec-WebSocket-Version: 13\r\n\r\n");
            flux.Write(demande, 0, demande.Length);
            flux.Flush();
            if (!Ligne().Contains(" 101")) throw new IOException("Réponse inattendue de la télé");
            while (Ligne().Length > 0)
            {
                // en-têtes ignorés
            }
        }

        string Ligne()
        {
            StringBuilder sb = new StringBuilder();
            while (true)
            {
                byte c = Octet();
                if (c == '\n') return sb.ToString();
                if (sb.Length > 8192) throw new IOException("Réponse trop longue");
                if (c != '\r') sb.Append((char)c);
            }
        }

        byte Octet()
        {
            int c = lecture.ReadByte();
            if (c < 0) throw new IOException("Connexion interrompue");
            return (byte)c;
        }

        byte[] Octets(int n)
        {
            byte[] b = new byte[n];
            int lus = 0;
            while (lus < n)
            {
                int k = lecture.Read(b, lus, n - lus);
                if (k <= 0) throw new IOException("Connexion interrompue");
                lus += k;
            }
            return b;
        }

        /// <summary>Lit les messages sur un fil à part. « fermee » n'est pas appelé après Fermer().</summary>
        public void Ecouter(Action<string> message, Action<string> fermee)
        {
            Thread fil = new Thread(delegate() { Lire(message, fermee); });
            fil.IsBackground = true;
            fil.Name = "tele-lecture";
            fil.Start();
        }

        void Lire(Action<string> message, Action<string> fermee)
        {
            string raison = "Connexion perdue";
            try
            {
                MemoryStream recu = new MemoryStream();
                while (true)
                {
                    byte entete = Octet();
                    byte taille = Octet();
                    int code = entete & 15;
                    long n = taille & 127;
                    if (n == 126 || n == 127)
                    {
                        byte[] longueur = Octets(n == 126 ? 2 : 8);
                        n = 0;
                        foreach (byte b in longueur) n = (n << 8) | b;
                    }
                    if ((taille & 128) != 0 || n < 0 || n + recu.Length > 8000000)
                        throw new IOException("Message invalide");
                    byte[] contenu = Octets((int)n);
                    if (code == 8)
                    {
                        raison = "Connexion fermée";
                        break;
                    }
                    if (code == 9)
                    {
                        Trame(10, contenu); // ping, on répond pong
                    }
                    else if (code != 10)
                    {
                        recu.Write(contenu, 0, contenu.Length);
                        if ((entete & 128) == 0) continue;
                        string texte = Encoding.UTF8.GetString(recu.ToArray());
                        recu.SetLength(0);
                        message(texte);
                    }
                }
            }
            catch (Exception)
            {
                // raison par défaut
            }
            bool voulu = ferme;
            Fermer();
            if (!voulu) fermee(raison);
        }

        public void Envoyer(string texte)
        {
            Trame(1, Encoding.UTF8.GetBytes(texte));
        }

        void Trame(int code, byte[] contenu)
        {
            if (contenu.Length > 65535) throw new IOException("Texte trop long");
            MemoryStream t = new MemoryStream();
            t.WriteByte((byte)(code | 128));
            if (contenu.Length < 126)
            {
                t.WriteByte((byte)(contenu.Length | 128));
            }
            else
            {
                t.WriteByte(126 | 128);
                t.WriteByte((byte)(contenu.Length >> 8));
                t.WriteByte((byte)contenu.Length);
            }
            byte[] masque = new byte[4];
            alea.GetBytes(masque);
            t.Write(masque, 0, 4);
            for (int i = 0; i < contenu.Length; i++) t.WriteByte((byte)(contenu[i] ^ masque[i & 3]));
            byte[] tout = t.ToArray();
            lock (verrou)
            {
                flux.Write(tout, 0, tout.Length);
                flux.Flush();
            }
        }

        public void Fermer()
        {
            ferme = true;
            tcp.Close();
        }
    }

    /// <summary>Le certificat n'est pas celui du premier jumelage.</summary>
    class AutreTeleException : Exception
    {
    }
}
