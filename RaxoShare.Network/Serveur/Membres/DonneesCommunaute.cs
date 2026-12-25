namespace RaxoShare.Network.Serveur;

/// <summary>Forums et messages privés, dans un fichier séparé des comptes.</summary>
public sealed class DonneesCommunaute
{
    public sealed class Forum
    {
        public string Id { get; set; } = DepotMembres.NewId();
        public string Name { get; set; } = "";
        public string Description { get; set; } = "";
        public bool Locked { get; set; }
    }

    public sealed class Topic
    {
        public string Id { get; set; } = DepotMembres.NewId();
        public string ForumId { get; set; } = "";
        public string Title { get; set; } = "";
        public bool Pinned { get; set; }
        public bool Locked { get; set; }

        /// <summary>Le premier message ouvre le sujet : il y en a toujours au moins un.</summary>
        public List<Post> Posts { get; set; } = [];
    }

    public sealed class Post
    {
        public string Id { get; set; } = DepotMembres.NewId();
        public string AuthorId { get; set; } = "";
        public string Text { get; set; } = "";
        public DateTimeOffset Date { get; set; } = DateTimeOffset.UtcNow;
        public bool Edited { get; set; }
    }

    public sealed class Message
    {
        public string Id { get; set; } = DepotMembres.NewId();
        public string From { get; set; } = "";
        public string To { get; set; } = "";
        public string Text { get; set; } = "";
        public DateTimeOffset Date { get; set; } = DateTimeOffset.UtcNow;
        public bool Read { get; set; }
    }

    public sealed class Report
    {
        public string Id { get; set; } = DepotMembres.NewId();
        public string Kind { get; set; } = "";
        public string TargetId { get; set; } = "";
        public string AuthorId { get; set; } = "";
        public string ReporterId { get; set; } = "";
        public string Text { get; set; } = "";
        public string Reason { get; set; } = "";
        public DateTimeOffset Date { get; set; } = DateTimeOffset.UtcNow;
    }

    public List<Forum> Forums { get; set; } = [];
    public List<Topic> Topics { get; set; } = [];
    public List<Message> Messages { get; set; } = [];
    public List<Report> Reports { get; set; } = [];

    public static DonneesCommunaute Default() =>
        new()
        {
            Forums =
            [
                new() { Name = "Général", Description = "Présentations, nouvelles et discussions libres." },
                new() { Name = "Autour des jeux", Description = "Astuces, records et jeux du moment." },
                new() { Name = "Entraide", Description = "Une question sur RaxoShare, un émulateur ou une manette." },
            ],
        };
}
