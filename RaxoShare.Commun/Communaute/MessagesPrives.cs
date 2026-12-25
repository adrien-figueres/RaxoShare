namespace RaxoShare.Commun;

public record InfosConversation(Auteur With, string LastText, bool LastMine, DateTimeOffset Date, int Unread);

public record MessagePrive(string Id, bool Mine, string Text, DateTimeOffset Date, bool Read);

public record Conversation(Auteur With, List<MessagePrive> Messages, bool CanSend);
