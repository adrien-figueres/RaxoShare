FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY Directory.Build.props .
COPY RaxoShare.Commun RaxoShare.Commun
COPY RaxoShare.BackOfficeWEB RaxoShare.BackOfficeWEB
COPY RaxoShare.Network/Serveur RaxoShare.Network/Serveur
RUN dotnet publish RaxoShare.Network/Serveur -c Release -o /out

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /out .
RUN mkdir /data && chown $APP_UID /data
USER $APP_UID
ENV DOTNET_EnableDiagnostics=0
EXPOSE 8443
VOLUME /data
ENTRYPOINT ["dotnet", "RaxoShare.Network.Serveur.dll"]
