FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY Directory.Build.props .
COPY RaxoShare.Commun RaxoShare.Commun
COPY RaxoShare.BackOfficeWEB RaxoShare.BackOfficeWEB
COPY RaxoShare.Network/Serveur RaxoShare.Network/Serveur
# « --os linux » écarte les bibliothèques de Windows et de macOS. Ni symboles, ni lanceur, ni fichier pour IIS.
RUN dotnet publish RaxoShare.Network/Serveur -c Release -o /out --os linux --no-self-contained \
        -p:DebugType=none -p:UseAppHost=false -p:IsTransformWebConfigDisabled=true \
    && mkdir /donnees

# Image réduite : sans shell ni gestionnaire de paquets. « extra » apporte les langues et les fuseaux horaires (TZ).
FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble-chiseled-extra
# Copié avant WORKDIR : /app appartient à root, le serveur ne peut pas modifier son propre code.
COPY --from=build /out /app
WORKDIR /app
COPY --from=build --chown=$APP_UID:$APP_UID /donnees /data
USER $APP_UID
ENV DOTNET_EnableDiagnostics=0
EXPOSE 8443
VOLUME /data
ENTRYPOINT ["dotnet", "RaxoShare.Network.Serveur.dll"]
