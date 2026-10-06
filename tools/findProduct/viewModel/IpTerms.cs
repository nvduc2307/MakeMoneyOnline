using System.Text.RegularExpressions;

namespace ManageLogin.tools.findProduct.viewModel
{
    /// <summary>
    /// Nhận diện nhanh các yếu tố có thể dính bản quyền (copyright) / nhãn hiệu (trademark) trong title hoặc brand:
    /// ký hiệu ®, ™, © và tên thương hiệu, nhân vật, thương hiệu phim / game / anime, đội thể thao, giải đấu, nghệ sĩ... phổ biến.
    /// Đây chỉ là danh sách từ khóa dựng sẵn để sàng lọc nhanh: KHÔNG đầy đủ và không thay cho việc tra cứu nhãn hiệu thật
    /// (USPTO), nên sản phẩm không bị đánh dấu vẫn có thể vi phạm. Từ dễ gây nhầm với từ thông thường (apple, frozen, supreme...) cố ý không đưa vào.
    /// </summary>
    public static class IpTerms
    {
        private static readonly string[] Terms =
        {
            // ----- Hoạt hình, phim, truyền hình -----
            "Disney", "Pixar", "Mickey Mouse", "Minnie Mouse", "Winnie the Pooh", "Toy Story", "Buzz Lightyear", "Finding Nemo", "Lion King", "Simba",
            "Aladdin", "Cinderella", "Snow White", "Little Mermaid", "Mulan", "Tinker Bell", "Peter Pan", "Moana", "Encanto", "Elsa and Anna", "Lilo & Stitch",
            "Marvel", "Avengers", "Spider-Man", "Spiderman", "Iron Man", "Captain America", "Thanos", "Deadpool", "Wolverine", "X-Men", "Black Panther",
            "Guardians of the Galaxy", "DC Comics", "Batman", "Superman", "Wonder Woman", "Harley Quinn", "Justice League",
            "Star Wars", "Mandalorian", "Baby Yoda", "Grogu", "Darth Vader", "Jedi", "Star Trek", "Doctor Who",
            "Harry Potter", "Hogwarts", "Gryffindor", "Slytherin", "Hufflepuff", "Ravenclaw", "Dumbledore", "Lord of the Rings", "Hobbit",
            "Game of Thrones", "House of the Dragon", "Stranger Things", "Squid Game", "Wednesday Addams", "Addams Family", "Barbie", "Oppenheimer",
            "Hunger Games", "Twilight Saga", "Percy Jackson", "Jurassic Park", "Jurassic World", "Back to the Future", "Ghostbusters", "Top Gun",
            "Terminator", "Godfather", "Scarface", "Pulp Fiction", "Seinfeld", "Breaking Bad", "Better Call Saul", "Walking Dead", "Yellowstone", "Bridgerton",
            "SpongeBob", "Patrick Star", "Nickelodeon", "Looney Tunes", "Bugs Bunny", "Daffy Duck", "Tweety", "Scooby-Doo", "Scooby Doo", "Tom and Jerry",
            "Flintstones", "Simpsons", "Homer Simpson", "Bart Simpson", "Family Guy", "South Park", "Rick and Morty", "Futurama", "Bob's Burgers",
            "Adventure Time", "Gravity Falls", "Bluey", "Peppa Pig", "Paw Patrol", "Cocomelon", "Sesame Street", "Elmo", "Cookie Monster", "Big Bird",
            "Grinch", "Dr. Seuss", "Dr Seuss", "Cat in the Hat", "Peanuts", "Snoopy", "Charlie Brown", "Garfield", "Care Bears", "My Little Pony",
            "Transformers", "Optimus Prime", "Power Rangers", "Teenage Mutant Ninja Turtles", "TMNT", "He-Man", "Thundercats", "Gundam",
            "Hello Kitty", "Sanrio", "Kuromi", "My Melody", "Cinnamoroll",
            // ----- Game, anime -----
            "Pokemon", "Pokémon", "Pikachu", "Charizard", "Nintendo", "Super Mario", "Mario Bros", "Luigi", "Zelda", "Kirby", "Donkey Kong", "Animal Crossing",
            "Minecraft", "Roblox", "Fortnite", "Among Us", "Sonic the Hedgehog", "Pac-Man", "Call of Duty", "Overwatch", "League of Legends", "Genshin",
            "Dragon Ball", "Naruto", "One Piece", "Demon Slayer", "Attack on Titan", "My Hero Academia", "Jujutsu Kaisen", "Sailor Moon", "Studio Ghibli",
            "Totoro", "Spirited Away", "Lego", "Hot Wheels", "Hasbro", "Mattel", "Funko", "Squishmallows", "Nerf", "Play-Doh", "Monopoly", "Scrabble", "Jenga",
            // ----- Nhạc, nghệ sĩ, người nổi tiếng -----
            "Taylor Swift", "Eras Tour", "Swiftie", "Beyonce", "Beyoncé", "Drake", "Kanye", "Travis Scott", "Bad Bunny", "Billie Eilish", "Ariana Grande",
            "Harry Styles", "One Direction", "BTS", "Blackpink", "Metallica", "Nirvana", "Pink Floyd", "Led Zeppelin", "AC/DC", "Guns N' Roses",
            "Rolling Stones", "The Beatles", "Ramones", "Grateful Dead", "Elvis Presley", "Michael Jackson", "Dolly Parton", "Morgan Wallen", "Zach Bryan",
            "Luke Combs", "Post Malone", "Olivia Rodrigo", "Sabrina Carpenter", "Chappell Roan", "Tupac", "Notorious B.I.G.", "Snoop Dogg", "Eminem",
            "Wu-Tang", "Run DMC", "Bob Marley", "Jimi Hendrix", "Willie Nelson", "Johnny Cash", "Fleetwood Mac", "Oprah",
            // ----- Thể thao -----
            "NFL", "NBA", "MLB", "NHL", "MLS", "NCAA", "WNBA", "WWE", "UFC", "FIFA", "World Cup", "Super Bowl", "March Madness", "Olympics", "Olympic Games",
            "NASCAR", "Formula 1", "Premier League", "Champions League", "Wimbledon", "PGA Tour",
            "Michael Jordan", "Air Jordan", "LeBron", "Kobe Bryant", "Lionel Messi", "Cristiano Ronaldo", "Tom Brady", "Patrick Mahomes", "Travis Kelce",
            "Caitlin Clark", "Shohei Ohtani", "Tiger Woods",
            "Dallas Cowboys", "Green Bay Packers", "Kansas City Chiefs", "Philadelphia Eagles", "San Francisco 49ers", "New England Patriots",
            "Pittsburgh Steelers", "Chicago Bears", "Miami Dolphins", "Buffalo Bills", "Detroit Lions", "Baltimore Ravens", "Denver Broncos", "Las Vegas Raiders",
            "New York Giants", "New York Jets", "Seattle Seahawks", "Cincinnati Bengals", "Cleveland Browns", "Houston Texans", "Indianapolis Colts",
            "Jacksonville Jaguars", "Los Angeles Rams", "Los Angeles Chargers", "Minnesota Vikings", "New Orleans Saints", "Tampa Bay Buccaneers",
            "Tennessee Titans", "Washington Commanders", "Arizona Cardinals", "Atlanta Falcons", "Carolina Panthers",
            "Los Angeles Lakers", "Boston Celtics", "Golden State Warriors", "Chicago Bulls", "Miami Heat", "Brooklyn Nets", "New York Knicks",
            "New York Yankees", "Boston Red Sox", "Los Angeles Dodgers", "Chicago Cubs", "Atlanta Braves", "Houston Astros", "San Francisco Giants",
            "Manchester United", "Real Madrid", "FC Barcelona", "Liverpool FC", "Chelsea FC", "Arsenal FC", "Juventus", "Bayern Munich",
            // ----- Thương hiệu thời trang, đồ ăn thức uống, xe, công nghệ -----
            "Nike", "Adidas", "Puma", "Reebok", "Under Armour", "New Balance", "Converse", "Gucci", "Louis Vuitton", "Chanel", "Prada", "Versace", "Balenciaga",
            "Dior", "Hermes", "Burberry", "Tommy Hilfiger", "Ralph Lauren", "Lacoste", "Calvin Klein", "Levi's", "Carhartt", "Patagonia", "North Face",
            "Yeezy", "Hydro Flask", "Rolex", "Crayola",
            "Coca-Cola", "Coca Cola", "Pepsi", "Starbucks", "McDonald's", "Burger King", "Wendy's", "KFC", "Taco Bell", "Pizza Hut", "Domino's",
            "Chick-fil-A", "Dunkin", "Budweiser", "Bud Light", "Heineken", "Guinness", "Jack Daniel's", "Jim Beam", "Jameson", "Jägermeister", "Tito's",
            "Fireball", "Hennessy", "Red Bull", "Monster Energy", "Mountain Dew", "Dr Pepper", "Fanta", "Oreo", "Pringles", "Doritos", "Cheetos", "Hershey",
            "M&M's", "Skittles", "Reese's", "Kit Kat", "Nutella", "Pop-Tarts", "Cheez-It", "Kellogg", "Lucky Charms",
            "Harley-Davidson", "Harley Davidson", "Jeep", "Chevrolet", "Chevy", "Ferrari", "Lamborghini", "Porsche", "BMW", "Mercedes-Benz", "Toyota", "Honda",
            "Yamaha", "Kawasaki", "Ducati", "John Deere", "Caterpillar", "Tesla",
            "iPhone", "MacBook", "Netflix", "Spotify", "Instagram", "Facebook", "TikTok", "YouTube",
            // ----- Cụm báo hiệu hàng có bản quyền -----
            "officially licensed", "licensed product",
        };

        private static readonly Regex SymbolPattern = new("[®™©]", RegexOptions.Compiled);

        private static readonly Regex TermPattern = BuildTermPattern();

        private static Regex BuildTermPattern()
        {
            // Khớp nguyên từ, không phân biệt hoa thường; dấu cách trong cụm khớp với bất kỳ khoảng trắng nào.
            var alternatives = Terms
                .OrderByDescending(t => t.Length)
                .Select(t => Regex.Escape(t).Replace("\\ ", @"\s+"));
            return new Regex(@"(?<![\p{L}\p{N}])(?:" + string.Join("|", alternatives) + @")(?![\p{L}\p{N}])",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);
        }

        /// <summary>true nếu text có ký hiệu ®™© hoặc chứa tên thương hiệu / nhân vật trong danh sách.</summary>
        public static bool IsMatch(string? text)
        {
            if (string.IsNullOrWhiteSpace(text)) return false;
            text = text.Replace('’', '\'').Replace('‘', '\'');
            return SymbolPattern.IsMatch(text) || TermPattern.IsMatch(text);
        }
    }
}
