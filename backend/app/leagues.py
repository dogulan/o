"""Kapsanan 10 Avrupa ligi.

- `id`: API-Football lig kimliği
- `odds_key`: The Odds API spor anahtarı
- `avg_home` / `avg_away`: lig geneli maç başı ev/deplasman gol ortalaması (Poisson tabanı)
- `teams`: demo modu için takım listesi ve 0-100 arası güç puanı
"""
from __future__ import annotations

LEAGUES: list[dict] = [
    {
        "id": 203, "code": "TR", "name": "Süper Lig", "country": "Türkiye",
        "odds_key": "soccer_turkey_super_league", "avg_home": 1.58, "avg_away": 1.22,
        "slots": ["14:30", "17:00", "20:00"],
        "teams": [
            ("Galatasaray", 90), ("Fenerbahçe", 88), ("Beşiktaş", 80), ("Trabzonspor", 75),
            ("Başakşehir", 70), ("Samsunspor", 68), ("Göztepe", 66), ("Eyüpspor", 61),
            ("Kasımpaşa", 60), ("Konyaspor", 58), ("Alanyaspor", 60), ("Antalyaspor", 56),
            ("Kayserispor", 54), ("Gaziantep FK", 57), ("Çaykur Rizespor", 58),
            ("Kocaelispor", 55), ("Gençlerbirliği", 54), ("Fatih Karagümrük", 52),
        ],
    },
    {
        "id": 39, "code": "GB-ENG", "name": "Premier League", "country": "İngiltere",
        "odds_key": "soccer_epl", "avg_home": 1.62, "avg_away": 1.32,
        "slots": ["15:00", "17:30", "18:00", "20:30"],
        "teams": [
            ("Arsenal", 91), ("Liverpool", 90), ("Manchester City", 89), ("Chelsea", 84),
            ("Newcastle United", 80), ("Manchester United", 78), ("Aston Villa", 78),
            ("Tottenham Hotspur", 77), ("Brighton", 74), ("Crystal Palace", 72),
            ("Nottingham Forest", 72), ("Bournemouth", 71), ("Brentford", 70), ("Fulham", 70),
            ("Everton", 68), ("West Ham United", 67), ("Leeds United", 64),
            ("Wolverhampton", 63), ("Sunderland", 63), ("Burnley", 60),
        ],
    },
    {
        "id": 140, "code": "ES", "name": "La Liga", "country": "İspanya",
        "odds_key": "soccer_spain_la_liga", "avg_home": 1.45, "avg_away": 1.10,
        "slots": ["15:00", "17:15", "19:30", "22:00"],
        "teams": [
            ("Barcelona", 92), ("Real Madrid", 91), ("Atlético Madrid", 85), ("Villarreal", 79),
            ("Athletic Club", 78), ("Real Betis", 75), ("Real Sociedad", 72), ("Celta Vigo", 70),
            ("Sevilla", 68), ("Valencia", 67), ("Osasuna", 67), ("Girona", 66),
            ("Rayo Vallecano", 66), ("Espanyol", 66), ("Getafe", 65), ("Mallorca", 64),
            ("Alavés", 63), ("Elche", 62), ("Levante", 61), ("Real Oviedo", 59),
        ],
    },
    {
        "id": 78, "code": "DE", "name": "Bundesliga", "country": "Almanya",
        "odds_key": "soccer_germany_bundesliga", "avg_home": 1.75, "avg_away": 1.40,
        "slots": ["17:30", "20:30", "22:30"],
        "teams": [
            ("Bayern München", 93), ("Borussia Dortmund", 84), ("Bayer Leverkusen", 83),
            ("RB Leipzig", 80), ("VfB Stuttgart", 78), ("Eintracht Frankfurt", 78),
            ("Hoffenheim", 73), ("SC Freiburg", 72), ("Mainz 05", 69), ("Wolfsburg", 67),
            ("Borussia Mönchengladbach", 67), ("Werder Bremen", 66), ("Union Berlin", 65),
            ("Augsburg", 64), ("1. FC Köln", 63), ("Hamburger SV", 62), ("Heidenheim", 60),
            ("St. Pauli", 60),
        ],
    },
    {
        "id": 135, "code": "IT", "name": "Serie A", "country": "İtalya",
        "odds_key": "soccer_italy_serie_a", "avg_home": 1.50, "avg_away": 1.16,
        "slots": ["14:30", "17:00", "20:00", "22:45"],
        "teams": [
            ("Inter", 89), ("Napoli", 87), ("AC Milan", 84), ("Juventus", 83), ("Atalanta", 81),
            ("AS Roma", 80), ("Como", 76), ("Bologna", 76), ("Lazio", 75), ("Fiorentina", 72),
            ("Torino", 68), ("Udinese", 66), ("Genoa", 65), ("Sassuolo", 65), ("Cagliari", 63),
            ("Parma", 63), ("Cremonese", 61), ("Lecce", 60), ("Hellas Verona", 60), ("Pisa", 59),
        ],
    },
    {
        "id": 61, "code": "FR", "name": "Ligue 1", "country": "Fransa",
        "odds_key": "soccer_france_ligue_one", "avg_home": 1.52, "avg_away": 1.20,
        "slots": ["17:00", "19:00", "21:05", "22:45"],
        "teams": [
            ("Paris Saint-Germain", 92), ("Olympique Marseille", 82), ("AS Monaco", 80),
            ("Olympique Lyon", 79), ("Lille", 78), ("Lens", 76), ("Strasbourg", 75), ("Nice", 72),
            ("Rennes", 72), ("Toulouse", 69), ("Brest", 67), ("Nantes", 64), ("Paris FC", 63),
            ("Auxerre", 62), ("Angers", 61), ("Lorient", 61), ("Le Havre", 60), ("Metz", 58),
        ],
    },
    {
        "id": 88, "code": "NL", "name": "Eredivisie", "country": "Hollanda",
        "odds_key": "soccer_netherlands_eredivisie", "avg_home": 1.80, "avg_away": 1.40,
        "slots": ["16:30", "18:45", "21:00", "22:00"],
        "teams": [
            ("PSV Eindhoven", 86), ("Feyenoord", 84), ("Ajax", 82), ("AZ Alkmaar", 78),
            ("FC Twente", 75), ("FC Utrecht", 74), ("NEC Nijmegen", 70), ("Go Ahead Eagles", 69),
            ("Heerenveen", 66), ("Groningen", 64), ("Sparta Rotterdam", 63), ("Fortuna Sittard", 62),
            ("PEC Zwolle", 62), ("Heracles Almelo", 60), ("NAC Breda", 60), ("Excelsior", 58),
            ("Volendam", 58), ("Telstar", 57),
        ],
    },
    {
        "id": 94, "code": "PT", "name": "Primeira Liga", "country": "Portekiz",
        "odds_key": "soccer_portugal_primeira_liga", "avg_home": 1.45, "avg_away": 1.12,
        "slots": ["18:30", "21:00", "23:30"],
        "teams": [
            ("Sporting CP", 88), ("Benfica", 87), ("FC Porto", 87), ("Braga", 79),
            ("Gil Vicente", 70), ("Vitória Guimarães", 70), ("Famalicão", 69), ("Estoril", 65),
            ("Moreirense", 64), ("Santa Clara", 64), ("Rio Ave", 63), ("Casa Pia", 62),
            ("Arouca", 61), ("Nacional", 60), ("Estrela Amadora", 59), ("Tondela", 58),
            ("Alverca", 58), ("AVS", 56),
        ],
    },
    {
        "id": 144, "code": "BE", "name": "Jupiler Pro League", "country": "Belçika",
        "odds_key": "soccer_belgium_first_div", "avg_home": 1.62, "avg_away": 1.26,
        "slots": ["16:00", "18:30", "21:45"],
        "teams": [
            ("Club Brugge", 84), ("Union Saint-Gilloise", 83), ("Anderlecht", 79), ("Genk", 77),
            ("Gent", 74), ("Antwerp", 74), ("Standard Liège", 70), ("Mechelen", 69),
            ("Charleroi", 68), ("Westerlo", 67), ("OH Leuven", 64), ("Cercle Brugge", 64),
            ("Sint-Truiden", 63), ("Zulte Waregem", 61), ("La Louvière", 59), ("Dender", 58),
        ],
    },
    {
        "id": 179, "code": "GB-SCT", "name": "Premiership", "country": "İskoçya",
        "odds_key": "soccer_spl", "avg_home": 1.52, "avg_away": 1.25,
        "slots": ["15:00", "17:30", "19:45"],
        "teams": [
            ("Celtic", 88), ("Rangers", 82), ("Heart of Midlothian", 74), ("Hibernian", 70),
            ("Aberdeen", 70), ("Motherwell", 66), ("Dundee United", 65), ("St Mirren", 63),
            ("Kilmarnock", 62), ("Dundee", 60), ("Falkirk", 60), ("Livingston", 59),
        ],
    },
]

LEAGUES_BY_ID: dict[int, dict] = {lg["id"]: lg for lg in LEAGUES}


def public_league(lg: dict) -> dict:
    return {k: lg[k] for k in ("id", "code", "name", "country")}
