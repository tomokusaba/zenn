FROM mcr.microsoft.com/dotnet/sdk:11.0.101-resolute AS build
WORKDIR /src
COPY . .
RUN dotnet publish -c Release -p:Features= -p:UseRuntimeAsync=false \
    -o /app --no-self-contained

FROM mcr.microsoft.com/dotnet/aspnet:11.0.1-resolute
ENV ASPNETCORE_URLS=http://+:8080
WORKDIR /app
COPY --from=build /app .
ENTRYPOINT ["dotnet", "BenchmarkApi.dll"]
