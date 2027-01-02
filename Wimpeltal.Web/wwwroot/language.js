import { extraLanguages, translated, addLabels } from "./locales.js";
import { profileKey, readPreference } from "./storage.js";

// UI copy keyed by the existing English captions. Keep each complete
// sentence together. Only lists and resource-flow labels share fragments.
const languages = ["it", "fr", "es", "nl", ...extraLanguages];
const splitCaptions = false;
const translations = new Map([
    ["Unknown", ["Sconosciuto","Inconnu","Desconocido","Onbekend"]],
    ["Your team wins.", ["La tua squadra vince.","Votre équipe gagne.","Tu equipo gana.","Je team wint."]],
    ["The AI team wins.", ["Vince la squadra dell’IA.","L’équipe de l’IA gagne.","Gana el equipo de la IA.","Het AI-team wint."]],
    ["Your team can still win.", ["La tua squadra può ancora vincere.","Votre équipe peut encore gagner.","Tu equipo aún puede ganar.","Je team kan nog winnen."]],
    ["Privacy", ["Privacy", "Confidentialité", "Privacidad", "Privacy"]],
    ["Startup log", ["Registro di avvio", "Journal de démarrage", "Registro de inicio", "Opstartlogboek"]],
    ["Tap Castle below, or swipe to find another site.", ["Tocca il castello in basso o scorri per cercare un altro posto.", "Touchez le château en bas ou balayez pour changer de lieu.", "Toca el castillo de abajo o desliza para buscar otro lugar.", "Tik onderaan op het kasteel of veeg naar een andere plek."]],
    ["Tap a castle site near trees and rocks. Swipe to pan and pinch to zoom.", ["Tocca un posto vicino ad alberi e rocce. Scorri per spostarti, usa due dita per lo zoom.", "Touchez un site près des arbres et des rochers. Balayez pour déplacer la carte, pincez pour zoomer.", "Toca un lugar cerca de árboles y rocas. Desliza el mapa y amplía con dos dedos.", "Tik bij bomen en rotsen op een kasteelplek. Veeg om te bewegen en zoom met twee vingers."]],
    ["Tap a flag or one of your roads. A new junction gets a flag automatically.", ["Tocca una bandiera o una tua strada. Al bivio viene piantata una bandiera.", "Touchez un drapeau ou une de vos routes. Un drapeau est placé au croisement.", "Toca una bandera o un camino propio. Se coloca una bandera en el cruce.", "Tik op een vlag of een eigen weg. Op de kruising komt vanzelf een vlag."]],
    ["Leave at least three tiles between military buildings.", ["Lascia tre caselle tra gli edifici militari.", "Laissez trois cases entre les bâtiments militaires.", "Deja tres casillas entre edificios militares.", "Laat drie vakken tussen militaire gebouwen."]],
    ["Tap Play to resume.", ["Tocca Gioca per continuare.", "Touchez Jouer pour reprendre.", "Toca Jugar para continuar.", "Tik op Spelen om verder te gaan."]],
    ["Tap Sites.", ["Tocca le aree edificabili.", "Touchez les sites.", "Toca los solares.", "Tik op bouwplaatsen."]],
    ["Tap a site · Tap the geologist again to cancel",["Tocca la meta · Ritocca il geologo per annullare","Touchez la cible · Touchez à nouveau le géologue pour annuler","Toca el destino · Vuelve a tocar al geólogo para cancelar","Tik op het doel · Tik opnieuw op de geoloog om te annuleren"]],
    ["Game menu", ["Menu di gioco","Menu du jeu","Menú del juego","Spelmenu"]],
    ["Return to your castle", ["Torna al castello","Revenir au château","Volver al castillo","Terug naar je kasteel"]],
    ["Tap to open · Hold to discard", ["Tocca per aprire · Tieni premuto per eliminare","Toucher pour ouvrir · Maintenir pour supprimer","Toca para abrir · Mantén para borrar","Tik om te openen · Houd ingedrukt om te verwijderen"]],
    ["Click to open | Discard oldest · Right-click", ["Apri | Elimina il più vecchio · Clic destro","Ouvrir | Supprimer le plus ancien · Clic droit","Abrir | Borrar el más antiguo · Clic derecho","Openen | Oudste verwijderen · Rechtsklik"]],
    ["The graphics device cannot fit the game textures.", ["Memoria grafica insufficiente per le texture del gioco.","Mémoire graphique insuffisante pour les textures du jeu.","No hay memoria gráfica suficiente para las texturas del juego.","Onvoldoende grafisch geheugen voor de speltexturen."]],
    ["Army command", ["Comando","Commandement","Mando militar","Legerleiding"]],
    ["Garrisoned", ["Con guarnigione","En garnison","Con guarnición","Bemand"]],
    ["Loading game …", ["Caricamento del gioco…","Chargement du jeu…","Cargando partida…","Spel laden…"]],
    ["Intro video", ["Filmato iniziale","Intro","Vídeo inicial","Introfilm"]],
    ["Skip", ["Salta","Passer","Saltar","Overslaan"]],
    ["Sound", ["Audio","Son","Sonido","Geluid"]],
    ["Wimpeltal game area", ["Area di gioco di Wimpeltal","Zone de jeu de Wimpeltal","Zona de juego de Wimpeltal","Speelveld van Wimpeltal"]],
    ["Press Control and F6 to move to the browser controls.", ["Premi Ctrl e F6 per passare ai comandi del browser.","Appuyez sur Ctrl et F6 pour accéder aux commandes du navigateur.","Pulsa Ctrl y F6 para acceder a los controles del navegador.","Druk op Ctrl en F6 voor de browserbediening."]],
    ["Supplies", ["Scorte","Provisions","Suministros","Voorraden"]],
    ["AI skill", ["Abilità IA","Niveau de l’IA","Nivel de la IA","AI-niveau"]],
    ["Game modes", ["Modalità di gioco","Modes de jeu","Modos de juego","Spelmodi"]],
    ["Resume game", ["Riprendi","Reprendre","Continuar","Hervatten"]],
    ["Could not resume this game.", ["Impossibile riprendere la partita.","Impossible de reprendre la partie.","No se pudo reanudar la partida.","Hervatten is niet gelukt."]],
    ["Autosave unavailable. Save manually.", ["Salvataggio automatico non disponibile. Salva manualmente.","Sauvegarde automatique indisponible. Sauvegardez manuellement.","Autoguardado no disponible. Guarda manualmente.","Automatisch opslaan niet beschikbaar. Sla handmatig op."]],
    ["New game", ["Nuova partita","Nouvelle partie","Nueva partida","Nieuw spel"]],
    ["Missions", ["Missioni","Missions","Misiones","Missies"]],
    ["Load game", ["Carica partita","Charger une partie","Cargar partida","Spel laden"]],
    ["Tutorial", ["Guida","Tutoriel","Tutorial","Speluitleg"]],
    ["Settings", ["Impostazioni","Paramètres","Ajustes","Instellingen"]],
    ["Game controls", ["Comandi di gioco","Commandes du jeu","Controles del juego","Spelbediening"]],
    ["Leave game?", ["Uscire dalla partita?","Quitter la partie ?","¿Salir de la partida?","Spel verlaten?"]],
    ["Without saving, progress since your last save will be lost.", ["Se esci senza salvare, perderai i progressi dall’ultimo salvataggio.","Sans sauvegarde, vous perdrez votre progression depuis la dernière sauvegarde.","Si sales sin guardar, perderás el progreso desde la última partida guardada.","Als je nu vertrekt zonder op te slaan, verlies je je voortgang sinds de laatste opslag."]],
    ["Save failed. Your game is still open.", ["Salvataggio non riuscito. La partita è ancora aperta.","Échec de la sauvegarde. La partie reste ouverte.","No se pudo guardar. La partida sigue abierta.","Opslaan mislukt. Je spel is nog open."]],
    ["Save and leave", ["Salva ed esci","Sauvegarder et quitter","Guardar y salir","Opslaan en afsluiten"]],
    ["Leave without saving", ["Esci senza salvare","Quitter sans sauvegarder","Salir sin guardar","Niet opslaan"]],
    ["Cancel", ["Annulla","Annuler","Cancelar","Annuleren"]],
    ["Settlement", ["Colonia","Colonie","Colonia","Nederzetting"]],
    ["Close", ["Chiudi","Fermer","Cerrar","Sluiten"]],
    ["Food", ["Cibo","Nourriture","Alimentos","Voedsel"]],
    ["Transport", ["Trasporto","Transport","Transporte","Vervoer"]],
    ["Warehouses", ["Magazzini","Entrepôts","Almacenes","Pakhuizen"]],
    ["Station knights", ["Assegna cavalieri","Affecter les chevaliers","Asignar caballeros","Ridders verdelen"]],
    ["Military", ["Esercito","Armée","Ejército","Leger"]],
    ["Statistics", ["Statistiche","Statistiques","Estadísticas","Statistieken"]],
    ["Options", ["Opzioni","Options","Opciones","Opties"]],
    ["Save", ["Salva","Sauvegarder","Guardar","Opslaan"]],
    ["You can close this tab now.", ["Ora puoi chiudere questa scheda.","Tu peux fermer cet onglet.","Ya puedes cerrar esta pestaña.","Je kunt dit tabblad nu sluiten."]],
    ["Open the app switcher and swipe up on Wimpeltal.", ["Apri il selettore app e scorri verso l’alto su Wimpeltal.","Ouvre le sélecteur d’apps et balaie Wimpeltal vers le haut.","Abre el selector de apps y desliza Wimpeltal hacia arriba.","Open de appkiezer en veeg Wimpeltal omhoog."]],
    ["Quit", ["Esci","Quitter","Salir","Afsluiten"]],
    ["Food chains", ["Filiera alimentare","Chaînes alimentaires","Cadenas de alimentos","Voedselketens"]],
    ["Material chains", ["Filiera dei materiali","Filières de matériaux","Cadenas de materiales","Materiaalketens"]],
    ["All warehouse stocks", ["Scorte totali","Stocks cumulés","Existencias totales","Totale voorraad"]],
    ["Stocks here", ["Scorte locali","Stocks sur place","Existencias locales","Lokale voorraad"]],
    ["Raw materials", ["Materie prime","Matières premières","Materias primas","Grondstoffen"]],
    ["Products", ["Prodotti","Produits","Productos","Producten"]],
    ["Stocks", ["Scorte","Stocks","Existencias","Voorraden"]],
    ["Settlers", ["Coloni","Colons","Colonos","Kolonisten"]],
    ["Realm report", ["Rapporto sul regno","Bilan du royaume","Informe del reino","Rijksoverzicht"]],
    ["Building score", ["Valore degli edifici","Valeur des bâtiments","Valor de edificios","Gebouwwaarde"]],
    ["Buildings", ["Edifici","Bâtiments","Edificios","Gebouwen"]],
    ["Display", ["Schermo","Affichage","Pantalla","Beeld"]],
    ["Main menu", ["Menu principale","Menu principal","Menú principal","Hoofdmenu"]],
    ["Fullscreen", ["Schermo intero","Plein écran","Pantalla completa","Volledig scherm"]],
    ["Score", ["Punti","Score","Puntos","Punten"]],
    ["Territory", ["Territorio","Territoire","Territorio","Grondgebied"]],
    ["Completed buildings", ["Edifici terminati","Bâtiments achevés","Edificios terminados","Voltooide gebouwen"]],
    ["Knights", ["Cavalieri","Chevaliers","Caballeros","Ridders"]],
    ["Military score", ["Forza militare","Force militaire","Poder militar","Legersterkte"]],
    ["Guard hut", ["Corpo di guardia","Poste de garde","Puesto de guardia","Wachthuis"]],
    ["Watchtower", ["Torre di guardia","Tour de guet","Atalaya","Wachttoren"]],
    ["Fortress", ["Fortezza","Forteresse","Fortaleza","Vesting"]],
    ["Training arena", ["Arena","Arène","Arena","Trainingsarena"]],
    ["Castle", ["Castello","Château","Castillo","Kasteel"]],
    ["Flag", ["Bandiera","Drapeau","Bandera","Vlag"]],
    ["Stonecutter", ["Scalpellino","Tailleur de pierre","Cantero","Steenhouwer"]],
    ["Woodcutter", ["Boscaiolo","Bûcheron","Leñador","Houthakker"]],
    ["Forester", ["Guardaboschi","Forestier","Guardabosques","Boswachter"]],
    ["Fishery", ["Capanno da pesca","Pêcherie","Pesquería","Visserij"]],
    ["Mill", ["Mulino","Moulin","Molino","Molen"]],
    ["Residence", ["Casa","Maison","Vivienda","Woonhuis"]],
    ["Warehouse", ["Magazzino","Entrepôt","Almacén","Pakhuis"]],
    ["Farm", ["Fattoria","Ferme","Granja","Boerderij"]],
    ["Pig farm", ["Porcilaia","Porcherie","Porqueriza","Varkensstal"]],
    ["Butcher", ["Macellaio","Boucher","Carnicero","Slager"]],
    ["Bakery", ["Panificio","Boulangerie","Panadería","Bakkerij"]],
    ["Brewery", ["Birrificio","Brasserie","Cervecería","Brouwerij"]],
    ["Food and beer", ["Cibo e birra","Nourriture et bière","Comida y cerveza","Voedsel en bier"]],
    ["Tavern", ["Taverna","Taverne","Taberna","Taveerne"]],
    ["Harbour", ["Porto","Port","Puerto","Haven"]],
    ["Shipyard", ["Cantiere navale","Chantier naval","Astillero","Scheepswerf"]],
    ["Seafaring", ["Nautica","Marine","Náutica","Scheepvaart"]],
    ["Stores 48 goods and loads ships", ["Conserva 48 merci e carica le navi","Stocke 48 marchandises et charge les navires","Guarda 48 mercancías y carga barcos","Bewaart 48 goederen en laadt schepen"]],
    ["Builds ships from planks and steel", ["Costruisce navi con assi e acciaio","Construit des navires en planches et en acier","Construye barcos con tablas y acero","Bouwt schepen van planken en staal"]],
    ["Merchant", ["Mercante","Marchand","Mercader","Handelaar"]],
    ["Build bridge", ["Costruisci ponte","Construire un pont","Construir puente","Brug bouwen"]],
    ["Demolish bridge", ["Demolisci ponte","Démolir le pont","Demoler puente","Brug slopen"]],
    ["Confirm demolition", ["Conferma demolizione","Confirmer la démolition","Confirmar demolición","Sloop bevestigen"]],
    ["Bowyer’s workshop", ["Bottega di archi","Archerie","Taller de arcos","Bogenmakerij"]],
    ["Supplies bows and arrow bundles to connected archer towers", ["Fornisce archi e fasci di frecce alle torri collegate","Livre des arcs et des bottes de flèches aux tours reliées","Entrega arcos y haces de flechas a las torres conectadas","Levert bogen en bundels pijlen aan aangesloten torens"]],
    ["Bow", ["Arco","Arc","Arco","Boog"]],
    ["Arrow bundle", ["Fascio di frecce","Botte de flèches","Haz de flechas","Bundel pijlen"]],
    ["Sends up to six goods to allies", ["Invia fino a sei merci agli alleati","Envoie jusqu’à six marchandises aux alliés","Envía hasta seis bienes a aliados","Stuurt tot zes goederen naar bondgenoten"]],
    ["Beer", ["Birra","Bière","Cerveza","Bier"]],
    ["Brews beer for the tavern and garrisons", ["Produce birra per la taverna e le guarnigioni","Brasse de la bière pour la taverne et les garnisons","Elabora cerveza para la taberna y las guarniciones","Brouwt bier voor de taveerne en garnizoenen"]],
    ["Each post consumes one beer every {m} minutes.", ["Ogni presidio consuma una birra ogni {m} minuti.","Chaque poste consomme une bière toutes les {m} minutes.","Cada puesto consume una cerveza cada {m} minutos.","Elke post verbruikt om de {m} minuten één bier."]],
    ["Guests work faster after a beer", ["Dopo una birra gli ospiti lavorano più in fretta","Après une bière, les clients travaillent plus vite","Tras una cerveza, los clientes trabajan más rápido","Na een biertje werken de gasten sneller"]],
    ["Sawmill", ["Segheria","Scierie","Aserradero","Zagerij"]],
    ["Steel mill", ["Acciaieria","Aciérie","Acería","Staalfabriek"]],
    ["Weaponsmith", ["Armaiolo","Armurier","Armero","Wapensmid"]],
    ["Gold smelter", ["Fonderia d’oro","Fonderie d’or","Fundición de oro","Goudsmelterij"]],
    ["Matches the survey sign", ["Corrisponde al cartello del geologo","Correspond au panneau du géologue","Coincide con la señal del geólogo","Past bij het bord van de geoloog"]],
    ["Stone mine", ["Cava di pietra","Carrière","Cantera","Steengroeve"]],
    ["Coal mine", ["Miniera di carbone","Mine de charbon","Mina de carbón","Kolenmijn"]],
    ["Iron mine", ["Miniera di ferro","Mine de fer","Mina de hierro","IJzermijn"]],
    ["Gold mine", ["Miniera d’oro","Mine d’or","Mina de oro","Goudmijn"]],
    ["Mining", ["Miniere","Extraction","Minería","Mijnbouw"]],
    ["Large site", ["Lotto grande","Grand terrain","Solar grande","Grote bouwplaats"]],
    ["Small site", ["Lotto piccolo","Petit terrain","Solar pequeño","Kleine bouwplaats"]],
    ["Mines", ["Miniere","Mines","Minas","Mijnen"]],
    ["Basics", ["Edifici di base","Bâtiments de base","Básicos","Basis"]],
    ["Production", ["Produzione","Production","Producción","Productie"]],
    ["Needs a large site", ["Serve un lotto grande","Grand terrain requis","Requiere un solar grande","Grote bouwplaats nodig"]],
    ["Another military building is within two tiles", ["Edificio militare a meno di tre caselle","Bâtiment militaire à moins de trois cases","Hay otro edificio militar a menos de tres casillas","Ander legergebouw binnen twee vakken"]],
    ["Unavailable here", ["Qui non è possibile","Impossible ici","No disponible aquí","Hier niet mogelijk"]],
    ["Trainee", ["Apprendista","Apprenti","Aprendiz","Leerling"]],
    ["Squire", ["Scudiero","Écuyer","Escudero","Schildknaap"]],
    ["Veteran", ["Veterano","Vétéran","Veterano","Veteraan"]],
    ["Elite", ["Élite","Élite","Élite","Elite"]],
    ["Knights here", ["Cavalieri qui","Chevaliers ici","Caballeros aquí","Ridders hier"]],
    ["Knights in the realm", ["Cavalieri del regno","Chevaliers du royaume","Caballeros del reino","Ridders in het rijk"]],
    ["Civilians", ["Civili","Civils","Civiles","Burgers"]],
    ["Knight", ["Cavaliere","Chevalier","Caballero","Ridder"]],
    ["Carrier", ["Portatore","Porteur","Porteador","Drager"]],
    ["Sailor", ["Marinaio","Marin","Marinero","Schipper"]],
    ["Digger", ["Sterratore","Terrassier","Excavador","Grondwerker"]],
    ["Builder", ["Muratore","Bâtisseur","Constructor","Bouwer"]],
    ["Sawyer", ["Segantino","Scieur","Aserrador","Zager"]],
    ["Mason", ["Scalpellino","Tailleur de pierre","Cantero","Steenhouwer"]],
    ["Miner", ["Minatore","Mineur","Minero","Mijnwerker"]],
    ["Smelter", ["Fonditore","Fondeur","Fundidor","Smelter"]],
    ["Fisher", ["Pescatore","Pêcheur","Pescador","Visser"]],
    ["Pig farmer", ["Allevatore di maiali","Éleveur de porcs","Porquero","Varkenshouder"]],
    ["Farmer", ["Contadino","Fermier","Agricultor","Boer"]],
    ["Miller", ["Mugnaio","Meunier","Molinero","Molenaar"]],
    ["Baker", ["Fornaio","Boulanger","Panadero","Bakker"]],
    ["Send geologist", ["Invia geologo","Envoyer un géologue","Enviar geólogo","Geoloog sturen"]],
    ["Click land or mountains · Esc to cancel", ["Fai clic sul terreno o sui monti · Esc per annullare","Cliquez sur le sol ou en montagne · Échap pour annuler","Pulsa en tierra o en la montaña · Esc para cancelar","Klik op land of in de bergen · Esc om te annuleren"]],
    ["Geologist sent to the nearest clear spot", ["Geologo inviato al punto libero più vicino","Géologue envoyé au point libre le plus proche","Geólogo enviado al lugar libre más cercano","Geoloog naar de dichtstbijzijnde vrije plek gestuurd"]],
    ["Geologist dispatched", ["Geologo inviato","Géologue envoyé","Geólogo enviado","Geoloog gestuurd"]],
    ["Cancel survey", ["Annulla sondaggio","Annuler le sondage","Cancelar sondeo","Bodemonderzoek annuleren"]],
    ["Survey cancelled", ["Sondaggio annullato","Sondage annulé","Sondeo cancelado","Bodemonderzoek geannuleerd"]],
    ["All geologists are out", ["Tutti i geologi sono impegnati","Tous les géologues sont en mission","Todos los geólogos están ocupados","Alle geologen zijn onderweg"]],
    ["Order queued · Game paused", ["Ordine registrato · Gioco in pausa","Ordre enregistré · Jeu en pause","Orden en cola · Juego en pausa","Opdracht ontvangen · Spel gepauzeerd"]],
    ["Choose a starting point in your territory", ["Scegli un punto di partenza nel tuo territorio","Choisis un départ sur ton territoire","Elige un punto de partida en tu territorio","Kies een startpunt in je eigen gebied"]],
    ["Surveys require open ground", ["Per i sondaggi serve terreno libero","Les sondages nécessitent un terrain libre","Los sondeos requieren terreno libre","Bodemonderzoek vereist open terrein"]],
    ["Already surveying this site", ["Sito già in esame","Site déjà en cours d’analyse","Ya se investiga este lugar","Deze plek wordt al onderzocht"]],
    ["No geologist available · Try again later", ["Nessun geologo libero · Riprova più tardi","Aucun géologue disponible · Réessayez plus tard","Sin geólogos disponibles · Inténtalo más tarde","Geen geoloog vrij · Probeer het later opnieuw"]],
    ["No land route to this site", ["Punto irraggiungibile via terra","Aucun accès terrestre à ce site","Sin acceso por tierra a este lugar","Deze plek is over land onbereikbaar"]],
    ["Geologist", ["Geologo","Géologue","Geólogo","Geoloog"]],
    ["Your avatar", ["Il tuo avatar","Ton avatar","Tu avatar","Je avatar"]],
    ["Male avatar", ["Avatar maschile","Avatar masculin","Avatar masculino","Mannelijke avatar"]],
    ["Female avatar", ["Avatar femminile","Avatar féminin","Avatar femenino","Vrouwelijke avatar"]],
    ["Human player", ["Giocatore umano","Joueur humain","Jugador humano","Menselijke speler"]],
    ["Add opponent", ["Aggiungi avversario","Ajouter un adversaire","Añadir rival","Tegenstander toevoegen"]],
    ["Change opponent", ["Cambia avversario","Changer d’adversaire","Cambiar rival","Tegenstander wisselen"]],
    ["Remove opponent", ["Rimuovi avversario","Retirer un adversaire","Eliminar rival","Tegenstander verwijderen"]],
    ["Total", ["Totale","Total","Total","Totaal"]],
    ["Secures the border with a small garrison", ["Presidia il confine con pochi cavalieri","Protège la frontière avec une petite garnison","Protege la frontera con una pequeña guarnición","Bewaakt de grens met een klein garnizoen"]],
    ["Defends territory and sends patrols", ["Difende il territorio e invia pattuglie","Défend le territoire et envoie des patrouilles","Defiende el territorio y envía patrullas","Verdedigt het gebied en stuurt patrouilles"]],
    ["Stronghold for a large garrison", ["Ospita una grande guarnigione","Abrite une grande garnison","Aloja una gran guarnición","Biedt plaats aan een groot garnizoen"]],
    ["Trains two knights from different garrisons", ["Allena due cavalieri di guarnigioni diverse","Entraîne deux chevaliers de garnisons différentes","Entrena a dos caballeros de distintas guarniciones","Traint twee ridders uit verschillende garnizoenen"]],
    ["Connects roads and transfers goods", ["Collega le strade e smista le merci","Relie les routes et transfère les marchandises","Une caminos y transfiere mercancías","Verbindt wegen en verdeelt goederen"]],
    ["Cuts building stone from nearby rocks", ["Ricava pietre dai massi vicini","Extrait des pierres des rochers voisins","Extrae piedra de las rocas cercanas","Hakt bouwstenen uit nabije rotsen"]],
    ["Fells nearby trees", ["Abbatte gli alberi vicini","Abat les arbres voisins","Tala árboles cercanos","Velt bomen in de buurt"]],
    ["Plants saplings in open spaces", ["Pianta alberi negli spazi liberi","Plante des arbres sur les terrains libres","Planta árboles en terrenos libres","Plant bomen op open plekken"]],
    ["Catches fish along nearby shores", ["Pesca lungo le rive vicine","Pêche le long des rives voisines","Pesca en las orillas cercanas","Vangt vis aan de oever"]],
    ["Grinds grain into flour", ["Macina il grano per produrre farina","Moud le blé en farine","Muele trigo para obtener harina","Maalt graan tot meel"]],
    ["Supports one advanced carrier", ["Ospita un portatore esperto","Accueille un porteur expérimenté","Aloja a un porteador experto","Biedt plaats aan één ervaren drager"]],
    ["Stores goods and houses workers", ["Conserva merci e ospita lavoratori","Stocke les marchandises et loge les ouvriers","Almacena mercancías y aloja trabajadores","Slaat goederen op en huisvest arbeiders"]],
    ["Sows and harvests grain on open ground", ["Semina e raccoglie grano sui terreni liberi","Sème et récolte le blé en terrain libre","Siembra y cosecha trigo en terrenos libres","Zaait en oogst graan op open grond"]],
    ["Feeds grain to pigs", ["Nutre i maiali con il grano","Nourrit les porcs avec du blé","Alimenta a los cerdos con trigo","Voert graan aan varkens"]],
    ["Turns pigs into meat", ["Ricava carne dai maiali","Transforme les porcs en viande","Obtiene carne de los cerdos","Verwerkt varkens tot vlees"]],
    ["Bakes bread from flour", ["Fa il pane con la farina","Prépare du pain avec la farine","Hace pan con harina","Bakt brood van meel"]],
    ["Saws logs into planks", ["Taglia i tronchi in assi","Scie les troncs en planches","Corta los troncos en tablas","Zaagt stammen tot planken"]],
    ["Smelts iron ore with coal to make steel", ["Fonde il ferro con il carbone per produrre acciaio","Produit de l’acier avec du minerai de fer et du charbon","Produce acero con mineral de hierro y carbón","Maakt staal van ijzererts en kolen"]],
    ["Smelts gold ore with coal to make gold bars", ["Fonde il minerale d’oro con il carbone per produrre lingotti","Produit des lingots avec du minerai d’or et du charbon","Produce lingotes con mineral de oro y carbón","Maakt goudstaven van gouderts en kolen"]],
    ["Produces equipment for knights", ["Fabbrica equipaggiamento per i cavalieri","Fabrique l’équipement des chevaliers","Fabrica equipo para los caballeros","Maakt uitrusting voor ridders"]],
    ["Extracts stone in the mountains", ["Estrae pietra in montagna","Extrait de la pierre en montagne","Extrae piedra en la montaña","Wint steen in de bergen"]],
    ["Mines coal for smelters and smithies", ["Estrae carbone per fonderie e fucine","Extrait du charbon pour les fonderies et les forges","Extrae carbón para fundiciones y forjas","Wint kolen voor smelterijen en smederijen"]],
    ["Mines ore for the gold smelter", ["Estrae minerale per la fonderia d’oro","Extrait du minerai pour la fonderie d’or","Extrae mineral para la fundición de oro","Wint erts voor de goudsmelterij"]],
    ["Mines ore for the steel mill", ["Estrae minerale per l’acciaieria","Extrait du minerai pour l’aciérie","Extrae mineral para la acería","Wint erts voor de staalfabriek"]],
    ["Build castle", ["Costruisci il castello","Construire le château","Construir castillo","Kasteel bouwen"]],
    ["Choose mine", ["Scegli miniera","Choisir une mine","Elegir mina","Mijn kiezen"]],
    ["Small building site", ["Lotto piccolo","Petit terrain","Solar pequeño","Kleine bouwplaats"]],
    ["Large building site", ["Lotto grande","Grand terrain","Solar grande","Grote bouwplaats"]],
    ["Place flag", ["Piazza bandiera","Placer un drapeau","Colocar bandera","Vlag plaatsen"]],
    ["Build road", ["Costruisci strada","Tracer une route","Construir camino","Weg aanleggen"]],
    ["Cannot build here", ["Qui non si può costruire","Construction impossible ici","No se puede construir aquí","Hier kun je niet bouwen"]],
    ["Demolish", ["Demolisci","Démolir","Demoler","Slopen"]],
    ["Remove road", ["Rimuovi strada","Retirer la route","Quitar camino","Weg wissen"]],
    ["Map", ["Mappa","Carte","Mapa","Kaart"]],
    ["Pause", ["Pausa","Pause","Pausa","Pauze"]],
    ["Normal speed", ["Velocità normale","Vitesse normale","Velocidad normal","Normale snelheid"]],
    ["Fast forward ×8 · Tab", ["Accelera ×8 · Tab","Accélérer ×8 · Tab","Acelerar ×8 · Tab","Versnellen ×8 · Tab"]],
    ["Messages", ["Messaggi","Messages","Mensajes","Berichten"]],
    ["Return", ["Torna","Retour","Volver","Terug"]],
    ["Close · Esc", ["Chiudi · Esc","Fermer · Échap","Cerrar · Esc","Sluiten · Esc"]],
    ["Win mission {n} first", ["Vinci prima la missione {n}","Gagnez d’abord la mission {n}","Gana primero la misión {n}","Win eerst missie {n}"]],
    ["Mission {n} unlocked", ["Missione {n} sbloccata","Mission {n} débloquée","Misión {n} desbloqueada","Missie {n} ontgrendeld"]],
    ["Progress not saved", ["Progressi non salvati","Progression non enregistrée","Progreso sin guardar","Voortgang niet opgeslagen"]],
    ["Start game", ["Inizia partita","Démarrer la partie","Empezar partida","Spel starten"]],
    ["Change game mode", ["Cambia modalità","Changer de mode de jeu","Cambiar modo de juego","Spelmodus wijzigen"]],
    ["Increase", ["Aumenta","Augmenter","Aumentar","Verhogen"]],
    ["Decrease", ["Riduci","Réduire","Reducir","Verlagen"]],
    ["Map size", ["Dimensioni mappa","Taille de la carte","Tamaño del mapa","Kaartgrootte"]],
    ["Size", ["Misura","Taille","Tamaño","Grootte"]],
    ["Toggle music", ["Attiva o disattiva musica","Activer ou couper la musique","Activar o desactivar música","Muziek aan of uit"]],
    ["Toggle sound effects", ["Attiva o disattiva effetti sonori","Activer ou couper les effets sonores","Activar o desactivar efectos de sonido","Geluidseffecten aan of uit"]],
    ["Fullscreen · F11", ["Schermo intero · F11","Plein écran · F11","Pantalla completa · F11","Volledig scherm · F11"]],
    ["Volume down", ["Abbassa volume","Baisser le volume","Bajar volumen","Zachter"]],
    ["Volume up", ["Alza volume","Monter le volume","Subir volumen","Harder"]],
    ["Next language", ["Lingua successiva","Langue suivante","Idioma siguiente","Volgende taal"]],
    ["Previous language", ["Lingua precedente","Langue précédente","Idioma anterior","Vorige taal"]],
    ["More settings", ["Altre impostazioni","Autres paramètres","Más ajustes","Meer instellingen"]],
    ["Camera controls", ["Comandi visuale","Commandes de la caméra","Controles de cámara","Camerabediening"]],
    ["Back to statistics", ["Torna alle statistiche","Retour aux statistiques","Volver a estadísticas","Terug naar statistieken"]],
    ["Save game · F5", ["Salva partita · F5","Sauvegarder · F5","Guardar partida · F5","Spel opslaan · F5"]],
    ["Quit game", ["Esci dalla partita","Quitter la partie","Salir de la partida","Spel afsluiten"]],
    ["New name", ["Nuovo nome","Nouveau nom","Nuevo nombre","Nieuwe naam"]],
    ["Promote carrier", ["Promuovi portatore","Promouvoir le porteur","Ascender porteador","Drager bevorderen"]],
    ["Send geologist", ["Invia geologo","Envoyer un géologue","Enviar geólogo","Geoloog sturen"]],
    ["Send patrol", ["Invia pattuglia","Envoyer une patrouille","Enviar patrulla","Patrouille sturen"]],
    ["Stock", ["Scorte","Stocks","Existencias","Voorraad"]],
    ["Occupants", ["Abitanti","Occupants","Ocupantes","Bewoners"]],
    ["Warehouse policies", ["Regole del magazzino","Règles de stockage","Reglas del almacén","Opslagregels"]],
    ["Next", ["Avanti","Suivant","Siguiente","Volgende"]],
    ["More buildings", ["Altri edifici","Autres bâtiments","Más edificios","Meer gebouwen"]],
    ["Close message", ["Chiudi messaggio","Fermer le message","Cerrar mensaje","Bericht sluiten"]],
    ["Launch attack", ["Avvia attacco","Lancer l’attaque","Iniciar ataque","Aanval starten"]],
    ["Connect nearby road", ["Collega la strada vicina","Relier le chemin voisin","Conectar el camino cercano","Naburige weg verbinden"]],
    ["More knights", ["Più cavalieri","Plus de chevaliers","Más caballeros","Meer ridders"]],
    ["Fewer knights", ["Meno cavalieri","Moins de chevaliers","Menos caballeros","Minder ridders"]],
    ["Allocate food to mines", ["Distribuisci cibo alle miniere","Répartir la nourriture entre les mines","Distribuir alimentos entre las minas","Voedsel over mijnen verdelen"]],
    ["Set transport priorities", ["Priorità di trasporto","Priorités de transport","Prioridades de transporte","Vervoersvolgorde kiezen"]],
    ["Set staffing and defence by border proximity", ["Regola guarnigione e difesa in base alla distanza dal confine","Régler les effectifs et la défense selon la distance à la frontière","Ajustar guarnición y defensa según la distancia a la frontera","Bezetting en verdediging instellen op afstand tot de grens"]],
    ["Choose map and players", ["Scegli mappa e giocatori","Choisir la carte et les joueurs","Elegir mapa y jugadores","Kaart en spelers kiezen"]],
    ["Play a scenario", ["Gioca uno scenario","Jouer un scénario","Jugar un escenario","Scenario spelen"]],
    ["Open a local save", ["Apri una partita locale","Ouvrir une sauvegarde locale","Abrir una partida local","Lokaal spel laden"]],
    ["Learn the basics", ["Impara le basi","Apprendre les bases","Aprender lo básico","De basis leren"]],
    ["Audio, language and display", ["Audio, lingua e schermo","Son, langue et affichage","Sonido, idioma y pantalla","Geluid, taal en beeld"]],
    ["Fish", ["Pesce","Poisson","Pescado","Vis"]],
    ["Pig", ["Maiale","Porc","Cerdo","Varken"]],
    ["Meat", ["Carne","Viande","Carne","Vlees"]],
    ["Grain", ["Grano","Blé","Trigo","Graan"]],
    ["Flour", ["Farina","Farine","Harina","Meel"]],
    ["Bread", ["Pane","Pain","Pan","Brood"]],
    ["Wood", ["Legno","Bois","Madera","Hout"]],
    ["Planks", ["Assi","Planches","Tablas","Planken"]],
    ["Stone", ["Pietra","Pierre","Piedra","Steen"]],
    ["Iron ore", ["Minerale di ferro","Minerai de fer","Mineral de hierro","IJzererts"]],
    ["Steel", ["Acciaio","Acier","Acero","Staal"]],
    ["Coal", ["Carbone","Charbon","Carbón","Kolen"]],
    ["Gold ore", ["Minerale d’oro","Minerai d’or","Mineral de oro","Gouderts"]],
    ["Gold", ["Oro","Or","Oro","Goud"]],
    ["Sword", ["Spada","Épée","Espada","Zwaard"]],
    ["Shield", ["Scudo","Bouclier","Escudo","Schild"]],
    ["Garrisons", ["Guarnigioni","Garnisons","Guarniciones","Garnizoenen"]],
    ["Construction", ["Cantieri","Chantiers","Obras","Bouw"]],
    ["Higher values give higher priority. Changes take effect immediately.", ["Più alto è il valore, maggiore è la priorità. Modifiche immediate.","Une valeur élevée augmente la priorité. Effet immédiat.","A mayor valor, mayor prioridad. Los cambios se aplican al instante.","Een hogere waarde geeft meer voorrang. Wijzigingen gaan meteen in."]],
    ["Top rows go first. Drag a row or use the arrows. On touchscreens, hold briefly.", ["Le prime righe hanno la precedenza. Trascina una riga o usa le frecce. Su schermo tattile tieni premuto brevemente.","Les premières lignes sont prioritaires. Glissez une ligne ou utilisez les flèches. Sur écran tactile, maintenez un instant.","Las primeras filas tienen prioridad. Arrastra una fila o usa las flechas. En pantallas táctiles, mantén pulsado un instante.","Bovenste rijen gaan voor. Versleep een rij of gebruik de pijlen. Houd even ingedrukt op een aanraakscherm."]],
    ["Reorder {good}", ["Sposta {good}","Déplacer {good}","Mover {good}","{good} verplaatsen"]],
    ["Move {good} up", ["Sposta {good} verso l’alto","Monter {good}","Subir {good}","{good} omhoog verplaatsen"]],
    ["Move {good} down", ["Sposta {good} verso il basso","Descendre {good}","Bajar {good}","{good} omlaag verplaatsen"]],
    ["{good}, rank {rank}", ["{good}, posizione {rank}","{good}, position {rank}","{good}, posición {rank}","{good}, plaats {rank}"]],
    ["Reset", ["Ripristina","Réinitialiser","Restablecer","Herstellen"]],
    ["Priority", ["Priorità","Priorité","Prioridad","Prioriteit"]],
    ["Guard duty", ["Guardia","Garde","Guardia","Wacht"]],
    ["Stay behind during attacks", ["Restano durante l’attacco","Restent pendant l’attaque","Se quedan al atacar","Blijven bij een aanval achter"]],
    ["How many knights should guard the buildings?", ["Quanti cavalieri devono sorvegliare gli edifici?","Combien de chevaliers doivent garder les bâtiments ?","¿Cuántos caballeros deben vigilar los edificios?","Hoeveel ridders moeten de gebouwen bewaken?"]],
    ["How many stay behind when you attack?", ["Quanti restano a difesa quando attacchi?","Combien restent sur place quand vous attaquez ?","¿Cuántos se quedan cuando atacas?","Hoeveel blijven achter als je aanvalt?"]],
    ["Few knights", ["Pochi cavalieri","Peu de chevaliers","Pocos caballeros","Weinig ridders"]],
    ["Many knights", ["Molti cavalieri","Beaucoup de chevaliers","Muchos caballeros","Veel ridders"]],
    ["Select zone", ["Scegli zona","Choisir une zone","Elegir zona","Zone kiezen"]],
    ["Interior", ["Interno","Intérieur","Interior","Binnenland"]],
    ["Near border", ["Confine","Zone frontalière","Frontera","Grensstreek"]],
    ["Front line", ["Prima linea","Front","Frente","Frontlinie"]],
    ["Changes apply immediately", ["Modifiche immediate","Effet immédiat","Cambios inmediatos","Direct van kracht"]],
    ["Level", ["Livello","Niveau","Nivel","Niveau"]],
    ["Jump to location · M to hide", ["Vai al punto · M per nascondere","Aller au lieu · M pour masquer","Ir al lugar · M para ocultar","Ga naar locatie · M om te verbergen"]],
    ["Build", ["Costruisci","Construire","Construir","Bouwen"]],
    ["Small building", ["Edificio piccolo","Petit bâtiment","Edificio pequeño","Klein gebouw"]],
    ["Mine", ["Miniera","Mine","Mina","Mijn"]],
    ["Road", ["Strada","Route","Camino","Weg"]],
    ["Cancel road", ["Annulla","Annuler","Cancelar","Annuleren"]],
    ["Click again to demolish", ["Clicca di nuovo per demolire","Cliquez à nouveau pour démolir","Vuelve a pulsar para demoler","Klik nogmaals om te slopen"]],
    ["Compare castle sites near trees and rocks. Bars estimate nearby gold, iron, coal and stone. Choose Castle below.", ["Confronta i siti vicino a boschi e rocce. Le barre stimano oro, ferro, carbone e pietra nei dintorni. Scegli Castello in basso.","Compare les sites près des bois et des rochers. Les barres estiment l’or, le fer, le charbon et la pierre à proximité. Choisis Château en bas.","Compara sitios cerca de árboles y rocas. Las barras estiman el oro, hierro, carbón y piedra cercanos. Elige Castillo abajo.","Vergelijk plekken bij bos en rotsen. De balken schatten goud, ijzer, kolen en steen in de buurt. Kies onderaan Kasteel."]],
    ["Select a castle symbol on open land near trees and rocks to see nearby deposits.", ["Scegli un castello su terreno libero vicino a boschi e rocce per vedere i giacimenti.","Choisis un symbole de château en terrain libre près des bois et des rochers pour voir les gisements.","Elige un símbolo de castillo en terreno libre cerca de árboles y rocas para ver los yacimientos.","Kies een kasteelsymbool op open terrein bij bomen en rotsen om de delfstoffen te zien."]],
    ["Build your castle", ["Costruisci il castello","Construisez votre château","Construye tu castillo","Bouw je kasteel"]],
    ["Cancel road building", ["Annulla costruzione strada","Annuler le tracé","Cancelar el camino","Wegaanleg annuleren"]],
    ["Open construction menu", ["Apri menu costruzioni","Ouvrir le menu de construction","Abrir el menú de construcción","Bouwmenu openen"]],
    ["Build small buildings", ["Costruisci edifici piccoli","Construire de petits bâtiments","Construir edificios pequeños","Kleine gebouwen bouwen"]],
    ["Toggle minimap · M", ["Mostra o nascondi la mappa · M","Afficher ou masquer la carte · M","Mostrar u ocultar mapa · M","Minikaart aan of uit · M"]],
    ["Sites", ["Lotti","Terrains","Solares","Percelen"]],
    ["Toggle sites · B. Right-click for alternate actions, right-drag to pan.", ["Lotti · B. Clic destro per altre azioni, trascina col destro per spostare la mappa.","Terrains · B. Clic droit pour les autres actions, faites glisser avec le bouton droit pour déplacer la carte.","Solares · B. Clic derecho para más acciones, arrastra con el derecho para mover el mapa.","Bouwplaatsen · B. Rechtsklik voor meer acties, sleep met rechts om de kaart te verschuiven."]],
    ["Home", ["Castello","Château","Castillo","Kasteel"]],
    ["Go to castle · H", ["Vai al castello · H","Aller au château · H","Ir al castillo · H","Naar kasteel · H"]],
    ["Mail", ["Posta","Courrier","Correo","Post"]],
    ["Open messages · Tab", ["Apri messaggi · Tab","Ouvrir les messages · Tab","Abrir mensajes · Tab","Berichten openen · Tab"]],
    ["Back", ["Indietro","Retour","Volver","Terug"]],
    ["Return to previous location", ["Torna al punto precedente","Revenir au lieu précédent","Volver al lugar anterior","Terug naar vorige locatie"]],
    ["Game time", ["Tempo di gioco","Temps de jeu","Tiempo de juego","Speeltijd"]],
    ["Pause · P · Space", ["Pausa · P · Spazio","Pause · P · Espace","Pausa · P · Espacio","Pauze · P · Spatie"]],
    ["Play", ["Gioca","Jouer","Jugar","Spelen"]],
    ["Normal speed · 0", ["Velocità normale · 0","Vitesse normale · 0","Velocidad normal · 0","Normale snelheid · 0"]],
    ["Fourfold speed · 9 or hold Tab", ["Velocità ×4 · 9 o tieni premuto Tab","Vitesse ×4 · 9 ou maintenir Tab","Velocidad ×4 · 9 o mantén Tab","Snelheid ×4 · 9 of houd Tab ingedrukt"]],
    ["Eightfold speed · 9 or hold Tab", ["Velocità ×8 · 9 o tieni premuto Tab","Vitesse ×8 · 9 ou maintenir Tab","Velocidad ×8 · 9 o mantén Tab","Snelheid ×8 · 9 of houd Tab ingedrukt"]],
    ["WebGL 2 is unavailable in this browser.", ["WebGL 2 non è disponibile in questo browser.","WebGL 2 est indisponible dans ce navigateur.","WebGL 2 no está disponible en este navegador.","WebGL 2 is niet beschikbaar in deze browser."]],
    ["Graphics rendering was interrupted. Reload the page to continue playing.", ["Grafica interrotta. Ricarica la pagina per continuare.","Affichage interrompu. Rechargez la page pour continuer.","Se interrumpió la imagen. Recarga la página para continuar.","Beeld onderbroken. Laad de pagina opnieuw om verder te spelen."]],
    ["Saved games could not be read.", ["Impossibile leggere le partite salvate.","Impossible de lire les sauvegardes.","No se pudieron leer las partidas guardadas.","De opgeslagen spellen konden niet worden gelezen."]],
    ["Download interrupted. Check your connection and try again.", ["Download interrotto. Controlla la connessione e riprova.","Téléchargement interrompu. Vérifiez votre connexion et réessayez.","Descarga interrumpida. Comprueba la conexión y vuelve a intentarlo.","Download onderbroken. Controleer je verbinding en probeer het opnieuw."]],
    ["An error interrupted the game.", ["Un errore ha interrotto la partita.","Une erreur a interrompu la partie.","Un error ha interrumpido la partida.","Een fout heeft het spel onderbroken."]],
    ["The game could not be loaded.", ["Impossibile caricare il gioco.","Impossible de charger le jeu.","No se pudo cargar el juego.","Het spel kon niet worden geladen."]],
    ["Try again", ["Riprova","Réessayer","Reintentar","Opnieuw proberen"]],
    ["Continue without loading saves", ["Continua senza caricare i salvataggi","Continuer sans charger les sauvegardes","Continuar sin cargar las partidas guardadas","Doorgaan zonder opgeslagen spellen te laden"]],
    ["Saving …", ["Salvataggio in corso …","Sauvegarde en cours …","Guardando …","Opslaan …"]],
    ["Game saved locally", ["Partita salvata in locale","Partie sauvegardée en local","Partida guardada localmente","Spel lokaal opgeslagen"]],
    ["Game saved locally and in the cloud", ["Partita salvata in locale e nel cloud","Partie sauvegardée en local et dans le cloud","Partida guardada localmente y en la nube","Spel lokaal en in de cloud opgeslagen"]],
    ["The browser could not save your game permanently.", ["Il browser non ha potuto salvare la partita in modo permanente.","Le navigateur n’a pas pu conserver la sauvegarde.","El navegador no pudo guardar la partida de forma permanente.","De browser kon het spel niet blijvend opslaan."]],
    ["Chapters", ["Capitoli","Chapitres","Capítulos","Hoofdstukken"]],
    ["First settlement", ["La prima colonia","Première colonie","Primera colonia","Eerste nederzetting"]],
    ["Wood and stone", ["Legno e pietra","Bois et pierre","Madera y piedra","Hout en steen"]],
    ["Food supply", ["Alimentazione","Alimentation","Alimentación","Voedselvoorziening"]],
    ["From ore to metal", ["Dal minerale al metallo","Du minerai au métal","Del mineral al metal","Van erts tot metaal"]],
    ["The weaponsmith", ["L’armaiolo","L’armurier","El armero","De wapensmid"]],
    ["Swords", ["Spade","Épées","Espadas","Zwaarden"]],
    ["Shields", ["Scudi","Boucliers","Escudos","Schilden"]],
    ["Secure the border", ["Proteggi il confine","Sécuriser la frontière","Proteger la frontera","De grens bewaken"]],
    ["Enemy territory", ["Territorio nemico","Territoire ennemi","Territorio enemigo","Vijandelijk gebied"]],
    ["Near the border, a knight moves in and expands your territory.", ["Vicino al confine, un cavaliere si insedia e amplia il territorio.","Près de la frontière, un chevalier s’installe et agrandit votre territoire.","Cerca de la frontera, un caballero se instala y amplía tu territorio.","Een ridder die een grenspost betrekt, breidt je gebied uit."]],
    ["Leave at least three tiles between military buildings.", ["Lascia almeno tre caselle tra gli edifici militari.","Laissez au moins trois cases entre les bâtiments militaires.","Deja al menos tres casillas entre edificios militares.","Houd minstens drie vakken tussen legergebouwen."]],
    ["Look for open space near the edge of your new territory.", ["Cerca spazio libero ai margini del nuovo territorio.","Cherchez un terrain libre en bordure du nouveau territoire.","Busca espacio libre en el límite del nuevo territorio.","Zoek open ruimte aan de rand van je nieuwe gebied."]],
    ["Build near a forest to harvest logs.", ["Costruisci vicino a un bosco per ottenere tronchi.","Construisez près d’une forêt pour obtenir des troncs.","Construye cerca del bosque para obtener troncos.","Bouw bij een bos om hout te kappen."]],
    ["Keep the route from the woodcutter short to get planks faster.", ["Una strada breve dal boscaiolo accelera la produzione di assi.","Un trajet court depuis le bûcheron accélère la livraison des planches.","Un camino corto desde el leñador agiliza la producción de tablas.","Houd de weg vanaf de houthakker kort voor een snellere aanvoer van planken."]],
    ["Your territory is growing", ["Il tuo territorio cresce", "Votre territoire s’agrandit", "Tu territorio crece", "Je gebied groeit"]],
    ["Once a knight moves into the guard hut, you gain land towards the rocks.", ["Quando un cavaliere entra nel corpo di guardia, guadagni terreno verso le rocce.", "Dès qu’un chevalier s’installe dans le poste de garde, vous gagnez du terrain vers les rochers.", "Cuando un caballero ocupe el puesto de guardia, ganarás terreno hacia las rocas.", "Zodra een ridder het wachthuis betrekt, win je land richting de rotsen."]],
    ["Reach the rocks first", ["Prima verso le rocce", "D’abord vers les rochers", "Primero hacia las rocas", "Eerst naar de rotsen"]],
    ["There is no stone on your land. First build a guard hut towards the rocks. The arrow shows the spot.", ["Sulla tua terra non c’è pietra. Costruisci prima un corpo di guardia verso le rocce. La freccia indica il punto.", "Il n’y a pas de pierre sur vos terres. Construisez d’abord un poste de garde vers les rochers. La flèche montre l’endroit.", "En tu tierra no hay piedra. Construye primero un puesto de guardia hacia las rocas. La flecha indica el lugar.", "Op jouw land is geen steen. Bouw eerst een wachthuis richting de rotsen. De pijl wijst de plek aan."]],
    ["Find large boulders with space below and to their right.", ["Cerca grandi massi con spazio libero in basso a destra.","Cherchez de gros rochers avec de la place en bas à droite.","Busca rocas grandes con espacio libre abajo a la derecha.","Zoek grote rotsen met vrije ruimte rechtsonder."]],
    ["Build by the water. Fish also feeds miners.", ["Costruisci sull’acqua. Il pesce nutre anche i minatori.","Construisez au bord de l’eau. Le poisson nourrit aussi les mineurs.","Construye junto al agua. El pescado también alimenta a los mineros.","Bouw aan het water. Mijnwerkers eten ook vis."]],
    ["Leave room for fields. Grain feeds the mill and pig farm.", ["Lascia spazio ai campi. Il grano serve al mulino e alla porcilaia.","Gardez de la place pour les champs. Le blé alimente le moulin et la porcherie.","Deja espacio para campos. El trigo abastece al molino y la porqueriza.","Laat ruimte voor akkers. Graan gaat naar de molen en de varkensstal."]],
    ["The mill turns grain from the farm into flour.", ["Il mulino macina il grano della fattoria in farina.","Le moulin transforme le blé de la ferme en farine.","El molino convierte el trigo de la granja en harina.","De molen maalt graan van de boerderij tot meel."]],
    ["Connect the bakery to the mill to receive flour.", ["Collega il panificio al mulino per ricevere farina.","Reliez la boulangerie au moulin pour recevoir de la farine.","Conecta la panadería al molino para recibir harina.","Verbind de bakkerij met de molen voor de aanvoer van meel."]],
    ["Pigs need grain from the farm.", ["I maiali mangiano il grano della fattoria.","Les porcs ont besoin du blé de la ferme.","Los cerdos necesitan trigo de la granja.","De varkens eten graan van de boerderij."]],
    ["Here pigs are processed into meat.", ["Qui si ricava carne dai maiali.","Les porcs sont transformés en viande ici.","Aquí se obtiene carne de los cerdos.","Hier wordt varkensvlees verwerkt."]],
    ["Send geologists from a mountain flag to locate deposits.", ["Invia geologi da una bandiera in montagna per cercare giacimenti.","Envoyez des géologues depuis un drapeau en montagne pour trouver des gisements.","Envía geólogos desde una bandera en la montaña para buscar yacimientos.","Stuur geologen vanaf een vlag in de bergen op zoek naar delfstoffen."]],
    ["Look for an iron deposit sign in the mountains.", ["Cerca un cartello del ferro in montagna.","Cherchez un panneau indiquant du fer en montagne.","Busca una señal de hierro en las montañas.","Zoek in de bergen naar een bord met ijzererts."]],
    ["Find a gold deposit and connect the mine to your food supply.", ["Trova un giacimento d’oro e collega la miniera alla rete alimentare.","Trouvez de l’or et assurez le ravitaillement de la mine.","Busca oro y conecta la mina a tu red de alimentos.","Zoek gouderts en verbind de mijn met je voedselvoorziening."]],
    ["Iron ore and coal make steel.", ["Il minerale di ferro e il carbone producono acciaio.","Le minerai de fer et le charbon donnent de l’acier.","El mineral de hierro y el carbón producen acero.","IJzererts en kolen leveren staal op."]],
    ["Gold ore and coal produce gold bars.", ["Il minerale d’oro e il carbone danno lingotti d’oro.","Le minerai d’or et le charbon donnent des lingots d’or.","El mineral de oro y el carbón producen lingotes de oro.","Gouderts en kolen leveren goudstaven op."]],
    ["The castle supplies steel and coal. Produce five swords and five shields.", ["Il castello fornisce acciaio e carbone. Produci cinque spade e cinque scudi.","Le château fournit l’acier et le charbon. Fabriquez cinq épées et cinq boucliers.","El castillo aporta acero y carbón. Produce cinco espadas y cinco escudos.","Het kasteel levert staal en kolen. Maak vijf zwaarden en vijf schilden."]],
    ["Chapter complete!", ["Capitolo completato!","Chapitre terminé !","¡Capítulo completado!","Hoofdstuk voltooid!"]],
    ["Keep playing or return via the game menu.", ["Continua a giocare o torna indietro dal menu di gioco.","Continuez à jouer ou revenez par le menu du jeu.","Sigue jugando o vuelve desde el menú del juego.","Speel verder of ga terug via het spelmenu."]],
    ["Use 8× to speed up.", ["Usa 8× per accelerare.","Utilisez 8× pour accélérer.","Usa 8× para acelerar.","Versnel met 8×."]],
    ["This site works. Choose Castle below or press 1. To pick a different site, pan with WASD and click a castle symbol.", ["Lotto adatto. Scegli Castello in basso o premi 1. Per cambiare, spostati con WASD e clicca su un castello.","Terrain adapté. Choisissez Château en bas ou appuyez sur 1. Pour changer, déplacez la carte avec WASD et cliquez sur un château.","Solar válido. Elige Castillo abajo o pulsa 1. Para cambiar, desplázate con WASD y pulsa en otro castillo.","Deze plek is geschikt. Kies onderaan Kasteel of druk op 1. Verplaats de kaart met WASD en klik op een ander kasteel om te wisselen."]],
    ["Choose a castle site", ["Scegli un lotto per il castello","Choisissez un terrain","Elige un solar para el castillo","Kies een kasteelplek"]],
    ["Click a castle symbol near trees and rocks. Use WASD or right-drag to pan. Scroll to zoom.", ["Clicca un castello vicino ad alberi e rocce. Spostati con WASD o trascina col destro. Usa la rotellina per lo zoom.","Cliquez sur un château près d’arbres et de rochers. Déplacez la carte avec WASD ou le bouton droit. Zoomez avec la molette.","Pulsa un castillo cerca de árboles y rocas. Mueve el mapa con WASD o arrastrando con el botón derecho. Usa la rueda para el zoom.","Klik op een kasteel bij bomen en rotsen. Beweeg met WASD of sleep met rechts. Zoom met het muiswiel."]],
    ["Finish the road", ["Completa la strada","Terminez la route","Completa el camino","Maak de weg af"]],
    ["Click a flag or one of your roads. A new junction gets a flag automatically. Esc cancels.", ["Clicca su una bandiera o una tua strada. Al bivio viene piantata una bandiera. Esc annulla.", "Cliquez sur un drapeau ou une de vos routes. Un drapeau est placé au croisement. Échap annule.", "Haz clic en una bandera o un camino propio. Se coloca una bandera en el cruce. Esc cancela.", "Klik op een vlag of een eigen weg. Op de kruising komt vanzelf een vlag. Esc annuleert."]],
    ["Start a road. Connect the site to the castle flag or a road to the castle.", ["Inizia una strada. Collega il cantiere alla bandiera del castello o a una strada che vi conduce.","Tracez un chemin vers le drapeau du château ou un chemin qui y mène.","Traza un camino a la bandera del castillo o a un camino que lleve al castillo.","Begin een weg. Verbind de bouwplaats met de kasteelvlag of een weg naar het kasteel."]],
    ["Select the flag at the site. A road to the castle brings builders and materials.", ["Scegli la bandiera del cantiere. La strada verso il castello porta muratori e materiali.","Choisissez le drapeau du chantier. Un chemin vers le château amène ouvriers et matériaux.","Elige la bandera de la obra. Por el camino al castillo llegan obreros y materiales.","Kies de vlag bij de bouwplaats. Via een weg naar het kasteel komen bouwers en materialen."]],
    ["Another military building is too close. Leave at least three tiles between them. Press B to show sites.", ["Un altro edificio militare è troppo vicino. Lascia almeno tre caselle. Premi B per vedere i lotti.","Autre bâtiment militaire trop proche. Laissez au moins trois cases. B affiche les terrains.","Otro edificio militar está demasiado cerca. Deja al menos tres casillas. Pulsa B para ver los solares.","Een legergebouw staat te dichtbij. Laat minstens drie vakken vrij. Druk op B voor de bouwplaatsen."]],
    ["Open the build menu and follow the highlight.", ["Apri il menu costruzioni e segui l’indicazione.","Ouvrez le menu de construction et suivez le repère.","Abre el menú de construcción y sigue el resaltado.","Open het bouwmenu en volg de markering."]],
    ["Press B to show sites.", ["Premi B per vedere i lotti.","B affiche les terrains.","Pulsa B para ver los solares.","Druk op B voor de bouwplaatsen."]],
    ["Choose a mine site.", ["Scegli un lotto per la miniera.","Choisissez un terrain minier.","Elige un solar para la mina.","Kies een plek voor een mijn."]],
    ["Select a large house symbol.", ["Scegli il simbolo di una casa grande.","Cliquez sur une grande maison.","Elige el icono de una casa grande.","Kies een groot huissymbool."]],
    ["Select a house symbol.", ["Scegli il simbolo di una casa.","Cliquez sur une maison.","Elige el icono de una casa.","Kies een huissymbool."]],
    ["Network connected", ["Rete collegata","Réseau connecté","Red conectada","Netwerk verbonden"]],
    ["Staff border posts with knights. Click an enemy military building in range to plan an attack.", ["Assegna cavalieri ai posti di confine. Fai clic su un edificio militare nemico a portata per pianificare un attacco.","Affectez des chevaliers aux postes frontières. Cliquez sur un bâtiment militaire ennemi à portée pour planifier une attaque.","Asigna caballeros a los puestos fronterizos. Haz clic en un edificio militar enemigo al alcance para planear un ataque.","Zet ridders op de grensposten. Klik op een vijandelijk legergebouw binnen bereik om een aanval te plannen."]],
    ["Carriers deliver goods. Check roads and supplies if production stalls.", ["I portatori consegnano le merci. Se la produzione si ferma, controlla strade e scorte.","Les porteurs livrent les marchandises. En cas d’arrêt, vérifiez les chemins et les stocks.","Los porteadores reparten mercancías. Si se para la producción, revisa caminos y reservas.","Dragers bezorgen de goederen. Controleer wegen en voorraden als de productie stilvalt."]],
    ["Game paused", ["Partita in pausa","Jeu en pause","Partida en pausa","Spel gepauzeerd"]],
    ["Press P or Play to resume.", ["Premi P o Gioca per riprendere.","Appuyez sur P ou Jouer pour reprendre.","Pulsa P o Jugar para continuar.","Druk op P of Spelen om door te gaan."]],
    ["This action failed. Your game continues.", ["Azione non riuscita. La partita continua.","Cette action a échoué. La partie continue.","La acción ha fallado. La partida continúa.","Deze actie is mislukt. Je spel gaat door."]],
    ["Graphics rendering was interrupted. Reload the page and choose Resume game in the main menu.", ["Grafica interrotta. Ricarica la pagina e scegli Riprendi nel menu principale.","Affichage interrompu. Rechargez la page et choisissez Reprendre dans le menu principal.","Se interrumpieron los gráficos. Recarga la página y elige Continuar en el menú principal.","Weergave onderbroken. Laad de pagina opnieuw en kies Hervatten in het hoofdmenu."]],
    ["Reload the page. In the main menu, Resume game continues from the last automatic save.", ["Ricarica la pagina. Nel menu principale, Riprendi continua dall’ultimo salvataggio automatico.","Rechargez la page. Dans le menu principal, Reprendre continue depuis la dernière sauvegarde automatique.","Recarga la página. En el menú principal, Continuar sigue desde el último guardado automático.","Laad de pagina opnieuw. In het hoofdmenu gaat Hervatten verder vanaf de laatste automatische opslag."]],
    // Package U (A8, A9): names without input hints, missing captions.
    ["Toggle minimap", ["Mostra o nascondi la mappa","Afficher ou masquer la carte","Mostrar u ocultar mapa","Minikaart aan of uit"]],
    ["Toggle sites", ["Mostra o nascondi i lotti","Afficher ou masquer les terrains","Mostrar u ocultar solares","Bouwplaatsen aan of uit"]],
    ["Fourfold speed", ["Velocità ×4","Vitesse ×4","Velocidad ×4","Snelheid ×4"]],
    ["Eightfold speed", ["Velocità ×8","Vitesse ×8","Velocidad ×8","Snelheid ×8"]],
    ["No new mail", ["Nessuna nuova posta","Pas de nouveau courrier","No hay correo nuevo","Geen nieuwe post"]],
    ["Select Geologist, then a spot in the mountains.", ["Scegli Geologo e poi un punto in montagna.","Choisissez Géologue, puis un endroit en montagne.","Elige Geólogo y luego un lugar en la montaña.","Kies Geoloog en dan een plek in de bergen."]],
    ["Train knights", ["Addestra cavalieri","Entraîner des chevaliers","Entrenar caballeros","Ridders trainen"]],
    ["Press and hold a building to see what it does", ["Tieni premuto un edificio per vedere a cosa serve","Maintenez un bâtiment appuyé pour voir son rôle","Mantén pulsado un edificio para ver para qué sirve","Houd een gebouw ingedrukt om te zien wat het doet"]],
    // Package M2 (2.3.77): result page, rivals, chronicle.
    ["Realm", ["Regno","Royaume","Reino","Rijk"]],
    ["Rivals", ["Rivali","Rivaux","Rivales","Rivalen"]],
    ["Objectives", ["Obiettivi","Objectifs","Objetivos","Doelen"]],
    ["History", ["Andamento","Évolution","Evolución","Verloop"]],
    ["Goals & rivals", ["Obiettivi e rivali","Buts et rivaux","Metas y rivales","Doelen en rivalen"]],
    ["Chronicle", ["Cronaca","Chronique","Crónica","Kroniek"]],
    ["Mission {n}", ["Missione {n}","Mission {n}","Misión {n}","Missie {n}"]],
    ["{n} of 3 pennants", ["{n} gagliardetti su 3","{n} fanions sur 3","{n} de 3 banderines","{n} van 3 wimpels"]],
    ["Winner", ["Vincitore","Vainqueur","Ganador","Winnaar"]],
    ["Castle fallen", ["Castello caduto","Château tombé","Castillo caído","Kasteel gevallen"]],
    ["In the game", ["In gioco","En jeu","En juego","In het spel"]],
    ["Your castle has fallen. The other realms fight on.", ["Il tuo castello è caduto. Gli altri regni continuano a combattere.","Votre château est tombé. Les autres royaumes continuent le combat.","Tu castillo ha caído. Los demás reinos siguen luchando.","Je kasteel is gevallen. De andere rijken vechten door."]],
    ["You can keep watching until one realm wins.", ["Puoi continuare a guardare finché un regno vince.","Vous pouvez continuer à regarder jusqu’à ce qu’un royaume gagne.","Puedes seguir mirando hasta que gane un reino.","Je kunt blijven kijken tot een rijk wint."]],
    ["{name} has won.", ["{name} ha vinto.","{name} a gagné.","{name} ha ganado.","{name} heeft gewonnen."]],
    ["Mission {n} won after {time} of game time.", ["Missione {n} vinta dopo {time} di gioco.","Mission {n} gagnée après {time} de jeu.","Misión {n} ganada tras {time} de juego.","Missie {n} gewonnen na {time} speeltijd."]],
    ["You defeated every other realm after {time} of game time.", ["Hai sconfitto tutti gli altri regni dopo {time} di gioco.","Vous avez vaincu tous les autres royaumes après {time} de jeu.","Has vencido a todos los demás reinos tras {time} de juego.","Je hebt alle andere rijken verslagen na {time} speeltijd."]],
    ["Course of all realms", ["Andamento di tutti i regni","Évolution de tous les royaumes","Evolución de todos los reinos","Verloop van alle rijken"]],
    ["The curves show game time from {from} to {to}; older points are merged.", ["Le curve mostrano il tempo di gioco da {from} a {to}; i punti più vecchi sono riuniti.","Les courbes montrent le temps de jeu de {from} à {to} ; les points plus anciens sont regroupés.","Las curvas muestran el tiempo de juego de {from} a {to}; los puntos anteriores están agrupados.","De lijnen tonen de speeltijd van {from} tot {to}; oudere punten zijn samengevoegd."]],
    ["Keep watching", ["Continua a guardare","Continuer à regarder","Seguir mirando","Blijven kijken"]],
    ["Next mission", ["Missione successiva","Mission suivante","Siguiente misión","Volgende missie"]],
    ["Keep playing", ["Continua a giocare","Continuer à jouer","Seguir jugando","Verder spelen"]],
    ["Again", ["Di nuovo","Rejouer","Otra vez","Opnieuw"]],
    ["Campaign complete", ["Campagna completata","Campagne terminée","Campaña completada","Veldtocht voltooid"]],
    ["New best time: {time} (before {old})", ["Nuovo record: {time} (prima {old})","Nouveau record : {time} (avant {old})","Nuevo récord: {time} (antes {old})","Nieuwe beste tijd: {time} (eerst {old})"]],
    ["Best time: {time}", ["Tempo migliore: {time}","Meilleur temps : {time}","Mejor tiempo: {time}","Beste tijd: {time}"]],
    ["Next pennant under {time}", ["Prossimo gagliardetto sotto {time}","Prochain fanion sous {time}","Siguiente banderín por debajo de {time}","Volgende wimpel onder {time}"]],
    ["Profile", ["Profilo","Profil","Perfil","Profiel"]],
    ["Castle founded", ["Castello fondato","Château fondé","Castillo fundado","Kasteel gesticht"]],
    ["{building} finished", ["{building} completato","{building} terminé","{building} terminado","{building} klaar"]],
    ["Building captured from {name}", ["Edificio conquistato a {name}","Bâtiment pris à {name}","Edificio conquistado a {name}","Gebouw veroverd op {name}"]],
    ["Building lost to {name}", ["Edificio perso contro {name}","Bâtiment perdu face à {name}","Edificio perdido ante {name}","Gebouw verloren aan {name}"]],
    ["Land lost to {name}", ["Terreno perso contro {name}","Terrain perdu face à {name}","Terreno perdido ante {name}","Land verloren aan {name}"]],
    ["Your castle has fallen", ["Il tuo castello è caduto","Votre château est tombé","Tu castillo ha caído","Je kasteel is gevallen"]],
    ["{name} is out", ["{name} è fuori gioco","{name} est éliminé","{name} queda fuera","{name} is uitgeschakeld"]],
    ["You win.", ["Hai vinto.","Vous gagnez.","Has ganado.","Je wint."]],
    ["{name} wins.", ["{name} vince.","{name} gagne.","{name} gana.","{name} wint."]],
    ["Nothing recorded yet.", ["Ancora nessun evento.","Rien d’enregistré pour l’instant.","Aún no hay nada registrado.","Nog niets vastgelegd."]],
    ["Show on the map", ["Mostra sulla mappa","Afficher sur la carte","Mostrar en el mapa","Op de kaart tonen"]],
    // Package M1 (2.3.77): mission selection.
    ["All missions", ["Tutte le missioni","Toutes les missions","Todas las misiones","Alle missies"]],
    ["Won", ["Vinta","Gagnée","Ganada","Gewonnen"]],
    ["Locked", ["Bloccata","Verrouillée","Bloqueada","Vergrendeld"]],
    // Package I1 (2.3.77): a texture that does not fit into graphics memory.
    ["The graphics memory is full. Reload the page. In the main menu, Resume game continues from the last automatic save.", ["La memoria grafica è piena. Ricarica la pagina. Nel menu principale, Riprendi continua dall’ultimo salvataggio automatico.","La mémoire graphique est pleine. Rechargez la page. Dans le menu principal, Reprendre continue depuis la dernière sauvegarde automatique.","La memoria gráfica está llena. Recarga la página. En el menú principal, Continuar sigue desde el último guardado automático.","Het grafisch geheugen is vol. Laad de pagina opnieuw. In het hoofdmenu gaat Hervatten verder vanaf de laatste automatische opslag."]],
    ["The graphics memory is full. Reload the page.", ["La memoria grafica è piena. Ricarica la pagina.", "La mémoire graphique est pleine. Rechargez la page.", "La memoria gráfica está llena. Recarga la página.", "Het grafisch geheugen is vol. Laad de pagina opnieuw."]],
    // R3-Web (2.3.77): after the last mission; earlier wins are not known.
    ["The last mission is won. Wimpeltal thanks you.", ["L’ultima missione è vinta. Wimpeltal ti ringrazia.","La dernière mission est gagnée. Wimpeltal vous remercie.","La última misión está ganada. Wimpeltal te da las gracias.","De laatste missie is gewonnen. Wimpeltal dankt je."]],
]);

// A caption without a translation shows the English text, never nothing.
// Each gap is noted once in window.wimpeltalMissingText for tests and
// diagnosis; language_keys.mjs fails the build on gaps it can see.
function translate(english, column) {
    const row = translations.get(english);
    if (column >= 4) {
        const extra = translated(english, languages[column]);
        if (extra) return extra;
    }
    if (row?.[column]) return row[column];
    for (const separator of [" → ", " · "]) {
        if (english.includes(separator))
            return english.split(separator).map(part => translate(part, column)).join(separator);
    }
    if (/[A-Za-z]/.test(english)) (window.wimpeltalMissingText ??= new Set()).add(english);
    return english;
}

let current = "de", column = -1;

const mapSizes = {
    de: ["Klein", "Mittel", "Gross", "Sehr gross", "Riesig"],
    en: ["Small", "Medium", "Large", "Very large", "Huge"],
    it: ["Piccola", "Media", "Grande", "Molto grande", "Enorme"],
    fr: ["Petite", "Moyenne", "Grande", "Très grande", "Immense"],
    es: ["Pequeño", "Mediano", "Grande", "Muy grande", "Enorme"],
    nl: ["Klein", "Middelgroot", "Groot", "Zeer groot", "Enorm"],
    pt: ["Pequeno", "Médio", "Grande", "Muito grande", "Enorme"],
    pl: ["Mała", "Średnia", "Duża", "Bardzo duża", "Ogromna"],
    tr: ["Küçük", "Orta", "Büyük", "Çok büyük", "Devasa"],
    zh: ["小", "中", "大", "特大", "超大"],
    hi: ["छोटा", "मध्यम", "बड़ा", "बहुत बड़ा", "विशाल"],
    ar: ["صغيرة", "متوسطة", "كبيرة", "كبيرة جدًا", "هائلة"],
    sv: ["Liten", "Mellan", "Stor", "Mycket stor", "Enorm"],
};

export function mapSizeName(size) {
    return mapSizes[current][size - 3] ?? browserText("Unbekannt", "Unknown");
}

export function browserText(german, english) {
    if (current === "de" || !english) return german || english || "";
    return column < 0 ? english : translate(english, column);
}

const pageLabels = [];
for (const [attribute, property] of [["data-en", "textContent"], ["data-label-en", "ariaLabel"], ["data-description-en", "ariaDescription"]]) {
    for (const element of document.querySelectorAll(`[${attribute}]`))
        pageLabels.push({element, property, de: element[property], en: element.getAttribute(attribute)});
}

function supported(value) {
    if (typeof value !== "string") return null;
    const code = value.trim().toLowerCase().replace(/^([a-z]{2})(?:-[a-z]{4})?(?:-[a-z]{2}|-\d{3})?$/, "$1");
    return ["system", "de", "en", ...languages].includes(code) ? code : null;
}

async function serverLanguage() {
    const controller = new AbortController();
    const timeout = setTimeout(() => controller.abort(), 2500);
    try {
        const response = await fetch("./game-config.json", {cache:"no-store", signal:controller.signal});
        if (response.ok) return supported((await response.json())?.language) ?? "system";
    } catch {
        // Offline, missing or malformed configuration must not prevent startup.
    } finally {
        clearTimeout(timeout);
    }
    return "system";
}

// Automatic follows the host setting, then the browser. A language link is
// temporary. Only an explicit change in Settings may update the saved choice.
const serverDefault = await serverLanguage();
let choice = supported(new URL(location.href).searchParams.get("lang"));
if (!choice) {
    try { choice = supported(profileKey("language")==="language" ? readPreference("language") : localStorage.getItem(profileKey("wimpeltal.language"))); } catch {}
    choice ??= "system";
}

// The unbundled source has both tables inline. The publisher moves each
// column to a separate file. Share in-flight requests and retry failures.
const loaded = new Map();
function prepareLanguage(value) {
    if (!splitCaptions) return;
    let code = supported(value) ?? "system";
    if (code === "system") code = serverDefault;
    if (code === "system") code = supported(navigator.language);
    const index = languages.indexOf(code);
    if (index < 0 || loaded.get(code) === true) return;
    if (!loaded.has(code)) {
        const pending = fetch("./captions-" + code + ".json").then(async response => {
            if (!response.ok) throw new Error("Missing captions " + code);
            const entries = await response.json();
            if (index >= 4) addLabels(entries, code);
            else for (const [key, value] of entries) {
                if (!translations.has(key)) translations.set(key, []);
                translations.get(key)[index] = value;
            }
            loaded.set(code, true);
            return true;
        }).catch(error => {
            loaded.delete(code);
            console.warn(error);
            return false;
        });
        loaded.set(code, pending);
    }
    return loaded.get(code);
}

let change = 0;
export function withLanguage(code, apply) {
    const id = ++change;
    const pending = prepareLanguage(code);
    if (!pending) return apply();
    pending.then(ok => { if (id === change && ok) apply(); });
}

export function languageChoice() { return choice; }
export function languagePreference() { return choice === "system" ? serverDefault : choice; }
export function chooseLanguage(value) {
    choice = supported(value) ?? "system";
    try { localStorage.setItem(profileKey("wimpeltal.language"), choice); } catch {}
    return languagePreference();
}

export function localize(language) {
    const code = language.toLowerCase().split("-")[0];
    column = languages.indexOf(code);
    current = column >= 0 || code === "de" ? code : "en";
    document.documentElement.lang = current;
    document.documentElement.dir = current === "ar" ? "rtl" : "ltr";
    const log = document.getElementById("boot-log");
    if (log) log.href = "./diagnose.html#" + current;
    const privacy = document.getElementById("privacy-link");
    if (privacy) privacy.href = "./privacy.html#" + current;
    for (const label of pageLabels)
        label.element[label.property] = browserText(label.de, label.en);
    document.dispatchEvent(new Event("wimpeltal-language"));
}

// The loading screen appears before .NET can resolve the saved preference.
const preference = languagePreference();
if (await prepareLanguage(preference) === false) choice = "en";
localize(languagePreference() === "system" ? navigator.language : languagePreference());
const loading = document.getElementById("loading");
if (loading && !loading.closest(".failed")) loading.hidden = false;

