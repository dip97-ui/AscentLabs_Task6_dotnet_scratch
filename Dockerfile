FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY src/GullyScorecard/GullyScorecard.csproj src/GullyScorecard/
RUN dotnet restore src/GullyScorecard/GullyScorecard.csproj
COPY src/GullyScorecard/ src/GullyScorecard/
RUN dotnet publish src/GullyScorecard/GullyScorecard.csproj -c Release -o /app

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=build /app .
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "GullyScorecard.dll"]
