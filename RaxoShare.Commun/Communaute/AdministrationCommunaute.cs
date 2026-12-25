namespace RaxoShare.Commun;

public record ReglagesCommunaute(bool Forums, bool Messages, bool MembersCreateTopics, int MessageDays);

public record AdministrationCommunaute(
    ReglagesCommunaute Settings,
    List<InfosForum> Forums,
    List<InfosSignalement> Reports,
    int Topics,
    int Posts,
    int Messages
);
