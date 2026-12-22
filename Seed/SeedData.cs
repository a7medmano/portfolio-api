using PortfolioApi.Models;

namespace PortfolioApi.Seed;

/// <summary>
/// Starting content, taken from the live portfolio at ahmedali.is-a.dev.
/// It lives in the database so the site reads it from the API instead of hard-coded templates.
/// </summary>
public static class SeedData
{
    public static readonly Service[] Services =
    {
        new()
        {
            Slug = "angular-applications",
            Title = "Angular Applications",
            Description = "Single-page apps built with Angular and TypeScript, with clear component boundaries, services, routing and RxJS for state and data flow.",
            Icon = "angular",
            Bullets = new[] { "Components & services", "Routing & forms", "RxJS & HTTP client" },
            SortOrder = 1
        },
        new()
        {
            Slug = "responsive-ui",
            Title = "Responsive UI",
            Description = "Interfaces that hold up from phone to desktop, written with semantic HTML, modern CSS and reusable UI pieces.",
            Icon = "layout",
            Bullets = new[] { "Mobile-first layouts", "Flexbox & Grid", "Bootstrap & Tailwind CSS" },
            SortOrder = 2
        },
        new()
        {
            Slug = "api-integration",
            Title = "API Integration",
            Description = "Connecting the interface to REST APIs with typed data and explicit loading and error states for every request.",
            Icon = "api",
            Bullets = new[] { "RESTful APIs", "Async data handling", "Error & empty states" },
            SortOrder = 3
        }
    };

    public static readonly Project[] Projects =
    {
        new()
        {
            Slug = "novadash",
            Title = "NovaDash",
            Summary = "An analytics dashboard built with Angular: users, posts, audience and catalog views with charts, plus reports and settings pages, all reading from a REST API.",
            Description = "An analytics dashboard built with Angular: users, posts, audience and catalog views with charts, plus reports and settings pages, all reading from a REST API.",
            Category = "Dashboard",
            TechStack = new[] { "Angular", "TypeScript", "RxJS", "ECharts", "REST API" },
            ImageUrl = "https://ahmedali.is-a.dev/assets/img/projects/novadash.webp",
            LiveUrl = "https://novadash-ng.vercel.app/",
            Featured = true,
            SortOrder = 1
        },
        new()
        {
            Slug = "dreamhome",
            Title = "DreamHome",
            Summary = "A real estate app built with Angular: buy and rent search with city, area and price filters, property details, a saved list and a side-by-side compare.",
            Description = "A real estate app built with Angular: buy and rent search with city, area and price filters, property details, a saved list and a side-by-side compare.",
            Category = "Real estate",
            TechStack = new[] { "Angular", "TypeScript", "Leaflet", "REST API" },
            ImageUrl = "https://ahmedali.is-a.dev/assets/img/projects/dreamhome.webp",
            LiveUrl = "https://dreamhome-ng.vercel.app/",
            Featured = true,
            SortOrder = 2
        },
        new()
        {
            Slug = "luxurystay",
            Title = "LuxuryStay",
            Summary = "A hotel booking app built with Angular: destination, dates, guests and rooms search, hotel listings and details, offers and saved trips.",
            Description = "A hotel booking app built with Angular: destination, dates, guests and rooms search, hotel listings and details, offers and saved trips.",
            Category = "Booking",
            TechStack = new[] { "Angular", "TypeScript", "RxJS", "REST API" },
            ImageUrl = "https://ahmedali.is-a.dev/assets/img/projects/luxurystay.webp",
            LiveUrl = "https://luxurystay-ng.vercel.app/",
            Featured = true,
            SortOrder = 3
        },
        new()
        {
            Slug = "taskpro",
            Title = "TaskPro",
            Summary = "A project management app built with Angular: a dashboard with live counts, a task board, and projects, team and calendar views on a REST API.",
            Description = "A project management app built with Angular: a dashboard with live counts, a task board, and projects, team and calendar views on a REST API.",
            Category = "Productivity",
            TechStack = new[] { "Angular", "TypeScript", "FullCalendar", "REST API" },
            ImageUrl = "https://ahmedali.is-a.dev/assets/img/projects/taskpro.webp",
            LiveUrl = "https://taskpro-ng.vercel.app/",
            Featured = true,
            SortOrder = 4
        },
        new()
        {
            Slug = "freshcart",
            Title = "FreshCart",
            Summary = "An e-commerce app built with Angular: login and registration, product browsing and a cart with add, update quantity, remove and clear, backed by a REST API.",
            Description = "An e-commerce app built with Angular: login and registration, product browsing and a cart with add, update quantity, remove and clear, backed by a REST API.",
            Category = "E-commerce",
            TechStack = new[] { "Angular", "TypeScript", "RxJS", "REST API" },
            ImageUrl = "https://ahmedali.is-a.dev/assets/img/projects/freshcart.webp",
            LiveUrl = "https://freshcart-ng.vercel.app/",
            Featured = false,
            SortOrder = 5
        },
        new()
        {
            Slug = "gameverse",
            Title = "GameVerse",
            Summary = "A game discovery and reviews app in vanilla JavaScript with an OOP architecture, live data from a REST API and loading and error states.",
            Description = "A game discovery and reviews app in vanilla JavaScript with an OOP architecture, live data from a REST API and loading and error states.",
            Category = "Vanilla JS",
            TechStack = new[] { "JavaScript", "OOP", "REST API", "HTML5", "CSS3" },
            ImageUrl = "https://ahmedali.is-a.dev/assets/img/projects/gameverse.webp",
            LiveUrl = "https://a7medmano.github.io/GameVerse/",
            Featured = false,
            SortOrder = 6
        },
        new()
        {
            Slug = "weather",
            Title = "WeatherApp",
            Summary = "A weather app that pulls live conditions from the OpenWeather API. Search updates the view and failed requests show a clear message.",
            Description = "A weather app that pulls live conditions from the OpenWeather API. Search updates the view and failed requests show a clear message.",
            Category = "Vanilla JS",
            TechStack = new[] { "JavaScript", "OpenWeather API", "HTML5", "CSS3" },
            ImageUrl = "https://ahmedali.is-a.dev/assets/img/projects/weather.webp",
            LiveUrl = "https://a7medmano.github.io/Weather-APP/",
            Featured = false,
            SortOrder = 7
        },
        new()
        {
            Slug = "mealify",
            Title = "Mealify",
            Summary = "A responsive restaurant landing page with a light and dark theme that remembers your choice, a loading screen and validated front-end forms.",
            Description = "A responsive restaurant landing page with a light and dark theme that remembers your choice, a loading screen and validated front-end forms.",
            Category = "Landing page",
            TechStack = new[] { "HTML5", "CSS3", "Bootstrap", "JavaScript" },
            ImageUrl = "https://ahmedali.is-a.dev/assets/img/projects/mealify.webp",
            LiveUrl = "https://a7medmano.github.io/Mealify-Website/",
            Featured = false,
            SortOrder = 8
        },
        new()
        {
            Slug = "smart-login",
            Title = "Smart Login System",
            Summary = "A login and sign-up system in JavaScript: input validation, accounts stored in localStorage and a welcome page that greets the signed-in user by name.",
            Description = "A login and sign-up system in JavaScript: input validation, accounts stored in localStorage and a welcome page that greets the signed-in user by name.",
            Category = "Vanilla JS",
            TechStack = new[] { "JavaScript", "localStorage", "HTML5", "CSS3" },
            ImageUrl = "https://ahmedali.is-a.dev/assets/img/projects/smartlogin.webp",
            LiveUrl = "https://a7medmano.github.io/Smart-Login/",
            Featured = false,
            SortOrder = 9
        }
    };

    public static readonly (string Category, string[] Names)[] Skills =
    {
        ("Frontend", new[]
        {
            "Angular", "TypeScript", "JavaScript (ES6+)", "RxJS", "NgRx", "Signals", "HTML5", "CSS3",
            "Sass / SCSS", "Tailwind CSS", "Bootstrap", "Angular Material", "PrimeNG", "FullCalendar",
            "ECharts", "ngx-translate", "GSAP", "Responsive design"
        }),
        ("Backend & Database", new[]
        {
            "C#", ".NET", "Entity Framework Core", "ADO.NET", "Dapper", "LINQ", "SQL Server", "IndexedDB", "OOP"
        }),
        ("API & Integrations", new[]
        {
            "RESTful APIs", "Angular HTTP client", "HTTP interceptors", "Algolia search", "Leaflet maps",
            "Postman", "Payment integration", "Google Auth"
        }),
        ("Tools & Testing", new[]
        {
            "Git", "GitHub", "VS Code", "Visual Studio", "Figma", "npm", "Vercel", "Jasmine", "Karma", "Storybook"
        }),
        ("AI & Development", new[]
        {
            "Cursor", "Claude", "Codex", "AI-assisted coding", "Debugging", "Refactoring", "Technical research"
        })
    };
}
