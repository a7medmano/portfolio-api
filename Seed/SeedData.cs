using PortfolioApi.Models;

namespace PortfolioApi.Seed;

/// <summary>
/// Starting content, taken from the live portfolio at ahmedali.is-a.dev.
/// It lives in the database so the site reads it from the API instead of hard-coded templates.
/// </summary>
public static class SeedData
{
    /// <summary>The services the site starts with.</summary>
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

    /// <summary>The projects the site starts with, taken from the live portfolio.</summary>
    public static readonly Project[] Projects =
    {
        new()
        {
            Slug = "novadash",
            Title = "NovaDash",
            Summary = "An analytics dashboard built with Angular: users, posts, audience and catalog views with charts, plus reports and settings pages, all reading from a REST API.",
            SummaryAr = "لوحة تحليلات بـ Angular: المستخدمين والمنشورات والجمهور والكتالوج برسوم بيانية، وصفحات تقارير وإعدادات، ببيانات من REST API.",
            Description = "An analytics dashboard built with Angular, backed by a REST API.",
            Category = "Frontend",
            TechStack = new[] { "Angular", "TypeScript", "RxJS", "REST API" },
            ImageUrl = "https://ahmedali.is-a.dev/assets/img/projects/novadash.webp",
            PreviewUrl = "https://ahmedali.is-a.dev/assets/img/projects/scroll/novadash.webp",
            LiveUrl = "https://novadash-ng.vercel.app/",
            RepoUrl = "https://github.com/a7medmano/novadash",
            AltText = "Screenshot of the NovaDash analytics dashboard",
            AltTextAr = "لقطة شاشة من لوحة تحليلات NovaDash",
            AriaLabel = "Open NovaDash live demo",
            AriaLabelAr = "افتح العرض المباشر لمشروع NovaDash",
            FeaturesEn = new[] { "Users, posts, audience and catalog views", "Charts", "Reports and settings pages", "Data loaded from a REST API" },
            FeaturesAr = new[] { "المستخدمين والمنشورات والجمهور والكتالوج", "رسوم بيانية", "صفحات تقارير وإعدادات", "بيانات محمّلة من REST API" },
            Featured = true,
            SortOrder = 1
        },
        new()
        {
            Slug = "dreamhome",
            Title = "DreamHome",
            Summary = "A real estate app built with Angular: buy and rent search with city, area and price filters, property details, a saved list and a side-by-side compare.",
            SummaryAr = "تطبيق عقارات بـ Angular: بحث بيع وإيجار بفلاتر المدينة والمساحة والسعر، وتفاصيل كل عقار، وقائمة محفوظة ومقارنة جنب لجنب.",
            Description = "A real estate app built with Angular, backed by a REST API.",
            Category = "Real estate",
            TechStack = new[] { "Angular", "TypeScript", "RxJS", "REST API" },
            ImageUrl = "https://ahmedali.is-a.dev/assets/img/projects/dreamhome.webp",
            PreviewUrl = "https://ahmedali.is-a.dev/assets/img/projects/scroll/dreamhome.webp",
            LiveUrl = "https://dreamhome-ng.vercel.app/",
            RepoUrl = "https://github.com/a7medmano/dreamhome",
            AltText = "Screenshot of the DreamHome property search page",
            AltTextAr = "لقطة شاشة من صفحة البحث في DreamHome",
            AriaLabel = "Open DreamHome live demo",
            AriaLabelAr = "افتح العرض المباشر لمشروع DreamHome",
            FeaturesEn = new[] { "Buy and rent search with city, area and price filters", "Property details", "Saved list", "Side-by-side compare" },
            FeaturesAr = new[] { "بحث بيع وإيجار بفلاتر المدينة والمساحة والسعر", "تفاصيل العقار", "قائمة محفوظة", "مقارنة جنب لجنب" },
            Featured = false,
            SortOrder = 2
        },
        new()
        {
            Slug = "luxurystay",
            Title = "LuxuryStay",
            Summary = "A hotel booking app built with Angular: destination, dates, guests and rooms search, hotel listings and details, offers and saved trips.",
            SummaryAr = "تطبيق حجز فنادق بـ Angular: بحث بالوجهة والتواريخ والضيوف والغرف، وقوائم فنادق وتفاصيلها، وعروض ورحلات محفوظة.",
            Description = "A hotel booking app built with Angular, backed by a REST API.",
            Category = "Booking",
            TechStack = new[] { "Angular", "TypeScript", "RxJS", "REST API" },
            ImageUrl = "https://ahmedali.is-a.dev/assets/img/projects/luxurystay.webp",
            PreviewUrl = "https://ahmedali.is-a.dev/assets/img/projects/scroll/luxurystay.webp",
            LiveUrl = "https://luxurystay-ng.vercel.app/",
            RepoUrl = "https://github.com/a7medmano/luxurystay",
            AltText = "Screenshot of the LuxuryStay hotel booking page",
            AltTextAr = "لقطة شاشة من صفحة حجز LuxuryStay",
            AriaLabel = "Open LuxuryStay live demo",
            AriaLabelAr = "افتح العرض المباشر لمشروع LuxuryStay",
            FeaturesEn = new[] { "Search by destination, dates, guests and rooms", "Hotel listings and details", "Offers", "Saved trips" },
            FeaturesAr = new[] { "بحث بالوجهة والتواريخ والضيوف والغرف", "قوائم فنادق وتفاصيلها", "عروض", "رحلات محفوظة" },
            Featured = false,
            SortOrder = 3
        },
        new()
        {
            Slug = "taskpro",
            Title = "TaskPro",
            Summary = "A project management app built with Angular: a dashboard with live counts, a task board, and projects, team and calendar views on a REST API.",
            SummaryAr = "تطبيق إدارة مهام بـ Angular: لوحة بأرقام حيّة، وبورد مهام، ومشاريع، وفريق، وتقويم، ببيانات من REST API.",
            Description = "A project management app built with Angular, backed by a REST API.",
            Category = "Productivity",
            TechStack = new[] { "Angular", "TypeScript", "RxJS", "REST API" },
            ImageUrl = "https://ahmedali.is-a.dev/assets/img/projects/taskpro.webp",
            PreviewUrl = "https://ahmedali.is-a.dev/assets/img/projects/scroll/taskpro.webp",
            LiveUrl = "https://taskpro-ng.vercel.app/",
            RepoUrl = "https://github.com/a7medmano/taskpro",
            AltText = "Screenshot of the TaskPro project dashboard",
            AltTextAr = "لقطة شاشة من لوحة مشاريع TaskPro",
            AriaLabel = "Open TaskPro live demo",
            AriaLabelAr = "افتح العرض المباشر لمشروع TaskPro",
            FeaturesEn = new[] { "Dashboard with live counts", "Task board", "Projects, team and calendar views", "Data loaded from a REST API" },
            FeaturesAr = new[] { "لوحة بأرقام حيّة", "بورد مهام", "مشاريع وفريق وتقويم", "بيانات محمّلة من REST API" },
            Featured = false,
            SortOrder = 4
        },
        new()
        {
            Slug = "freshcart",
            Title = "FreshCart",
            Summary = "An e-commerce app built with Angular: login and registration, product browsing and a cart with add, update quantity, remove and clear, backed by a REST API.",
            SummaryAr = "تطبيق متجر إلكتروني بـ Angular: تسجيل دخول وإنشاء حساب وتصفّح المنتجات وسلة (إضافة وتعديل الكمية وحذف وتفريغ) مدعومة بـ REST API.",
            Description = "An e-commerce app built with Angular, backed by a REST API.",
            Category = "E-commerce",
            TechStack = new[] { "Angular", "TypeScript", "RxJS", "REST API" },
            ImageUrl = "https://ahmedali.is-a.dev/assets/img/projects/freshcart.webp",
            PreviewUrl = "https://ahmedali.is-a.dev/assets/img/projects/scroll/freshcart.webp",
            LiveUrl = "https://freshcart-ng.vercel.app/",
            RepoUrl = "https://github.com/a7medmano/freshcart",
            AltText = "Screenshot of the FreshCart products page",
            AltTextAr = "لقطة شاشة من صفحة منتجات FreshCart",
            AriaLabel = "Open FreshCart live demo",
            AriaLabelAr = "افتح العرض المباشر لمشروع FreshCart",
            FeaturesEn = new[] { "Login and registration", "Product browsing", "Cart: add, update quantity, remove and clear", "Data loaded from a REST API" },
            FeaturesAr = new[] { "تسجيل الدخول وإنشاء حساب", "تصفّح المنتجات", "السلة: إضافة وتعديل الكمية وحذف وتفريغ", "بيانات محمّلة من REST API" },
            Featured = true,
            SortOrder = 5
        },
        new()
        {
            Slug = "gameverse",
            Title = "GameVerse",
            Summary = "A game discovery and reviews app in vanilla JavaScript with an OOP architecture, live data from a REST API and loading and error states.",
            SummaryAr = "تطبيق لاكتشاف الألعاب وتقييماتها بـ JavaScript خالصة وبنية كائنية، ببيانات حيّة من REST API وحالات تحميل وخطأ.",
            Description = "A game discovery and reviews app in vanilla JavaScript.",
            Category = "Vanilla JS",
            TechStack = new[] { "JavaScript", "OOP", "Bootstrap", "REST API" },
            ImageUrl = "https://ahmedali.is-a.dev/assets/img/projects/gameverse.webp",
            PreviewUrl = "https://ahmedali.is-a.dev/assets/img/projects/scroll/gameverse.webp",
            LiveUrl = "https://a7medmano.github.io/GameVerse/",
            RepoUrl = "https://github.com/a7medmano/GameVerse",
            AltText = "Screenshot of the GameVerse game listing",
            AltTextAr = "لقطة شاشة من قائمة ألعاب GameVerse",
            AriaLabel = "Open GameVerse live demo",
            AriaLabelAr = "افتح العرض المباشر لمشروع GameVerse",
            FeaturesEn = new[] { "Game discovery and reviews", "OOP architecture", "Live data from a REST API", "Loading and error states" },
            FeaturesAr = new[] { "اكتشاف الألعاب وتقييماتها", "بنية كائنية (OOP)", "بيانات حيّة من REST API", "حالات تحميل وخطأ" },
            Featured = true,
            SortOrder = 6
        },
        new()
        {
            Slug = "weather",
            Title = "WeatherApp",
            Summary = "A weather app that pulls live conditions from the OpenWeather API. Search updates the view and failed requests show a clear message.",
            SummaryAr = "تطبيق طقس يجلب الحالة الحالية من OpenWeather API. البحث يحدّث العرض، والطلبات الفاشلة تُظهر رسالة واضحة.",
            Description = "A weather app that pulls live conditions from the OpenWeather API.",
            Category = "Vanilla JS",
            TechStack = new[] { "JavaScript", "OpenWeather API", "CSS" },
            ImageUrl = "https://ahmedali.is-a.dev/assets/img/projects/weather.webp",
            PreviewUrl = "https://ahmedali.is-a.dev/assets/img/projects/scroll/weatherapp.webp",
            LiveUrl = "https://a7medmano.github.io/Weather-APP/",
            RepoUrl = "https://github.com/a7medmano/Weather-APP",
            AltText = "Screenshot of the WeatherApp search page",
            AltTextAr = "لقطة شاشة من صفحة بحث WeatherApp",
            AriaLabel = "Open WeatherApp live demo",
            AriaLabelAr = "افتح العرض المباشر لمشروع WeatherApp",
            FeaturesEn = new[] { "Live conditions from the OpenWeather API", "Search updates the view", "Failed requests show a clear message" },
            FeaturesAr = new[] { "حالة الطقس الحالية من OpenWeather API", "البحث يحدّث العرض", "الطلبات الفاشلة تُظهر رسالة واضحة" },
            Featured = false,
            SortOrder = 7
        },
        new()
        {
            Slug = "mealify",
            Title = "Mealify",
            Summary = "A responsive restaurant landing page with a light and dark theme that remembers your choice, a loading screen and validated front-end forms.",
            SummaryAr = "صفحة هبوط متجاوبة لمطعم بثيم فاتح وداكن يتذكّر اختيارك، وشاشة تحميل ونماذج مع تحقق من المدخلات.",
            Description = "A responsive restaurant landing page built with HTML, CSS and JavaScript, with a light and dark theme that remembers the visitor's choice.",
            Category = "Landing page",
            TechStack = new[] { "HTML", "CSS", "JavaScript" },
            ImageUrl = "https://ahmedali.is-a.dev/assets/img/projects/mealify.webp",
            PreviewUrl = "https://ahmedali.is-a.dev/assets/img/projects/scroll/mealify.webp",
            LiveUrl = "https://a7medmano.github.io/Mealify-Website/",
            RepoUrl = "https://github.com/a7medmano/Mealify-Website",
            AltText = "Screenshot of the Mealify restaurant landing page",
            AltTextAr = "لقطة شاشة من الصفحة الرئيسية لـ Mealify",
            AriaLabel = "Open Mealify live demo",
            AriaLabelAr = "افتح العرض المباشر لمشروع Mealify",
            FeaturesEn = new[] { "Light and dark theme that remembers your choice", "Loading screen", "Validated front-end forms", "Responsive layout" },
            FeaturesAr = new[] { "ثيم فاتح وداكن يتذكّر اختيارك", "شاشة تحميل", "نماذج مع تحقق من المدخلات", "تصميم متجاوب" },
            Featured = false,
            SortOrder = 8
        },
        new()
        {
            Slug = "smartlogin",
            Title = "Smart Login System",
            Summary = "A login and sign-up system in JavaScript: input validation, accounts stored in localStorage and a welcome page that greets the signed-in user by name.",
            SummaryAr = "نظام تسجيل دخول وإنشاء حساب بـ JavaScript: تحقق من صحة المدخلات، وتخزين الحسابات في localStorage، وصفحة رئيسية ترحيبية باسم المستخدم.",
            Description = "A login and sign-up system built with HTML, CSS and JavaScript.",
            Category = "Vanilla JS",
            TechStack = new[] { "HTML", "CSS", "JavaScript", "Bootstrap", "localStorage" },
            ImageUrl = "https://ahmedali.is-a.dev/assets/img/projects/smartlogin.webp",
            PreviewUrl = "https://ahmedali.is-a.dev/assets/img/projects/scroll/smartlogin.webp",
            LiveUrl = "https://a7medmano.github.io/Smart-Login/",
            RepoUrl = "https://github.com/a7medmano/Smart-Login",
            AltText = "Screenshot of the Smart Login System login page",
            AltTextAr = "لقطة شاشة من صفحة تسجيل الدخول في Smart Login System",
            AriaLabel = "Open Smart Login System live demo",
            AriaLabelAr = "افتح العرض المباشر لمشروع Smart Login System",
            FeaturesEn = new[] { "Email and password validation", "Accounts saved in localStorage", "Sign-up page with a name, email and password", "Welcome page that greets the signed-in user" },
            FeaturesAr = new[] { "تحقق من صحة الإيميل والباسورد", "حفظ الحسابات في localStorage", "صفحة إنشاء حساب بالاسم والإيميل والباسورد", "صفحة رئيسية ترحيبية باسم المستخدم" },
            Featured = false,
            SortOrder = 9
        }
    };

    /// <summary>The skill list, as categories and names.</summary>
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
