FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY autotrek.csproj ./
RUN dotnet restore autotrek.csproj

COPY . .
RUN dotnet publish autotrek.csproj -c Release -o /app/publish

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "autotrek.dll"]
