FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY src/MedRec.Api/MedRec.Api.csproj src/MedRec.Api/
RUN dotnet restore src/MedRec.Api/MedRec.Api.csproj
COPY src/ src/
RUN dotnet publish src/MedRec.Api/MedRec.Api.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
USER app
ENTRYPOINT ["dotnet", "MedRec.Api.dll"]
