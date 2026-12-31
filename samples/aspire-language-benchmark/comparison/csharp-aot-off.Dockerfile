FROM mcr.microsoft.com/dotnet/sdk:11.0.101-resolute AS build
RUN apt-get update \
    && apt-get install -y --no-install-recommends clang zlib1g-dev \
    && rm -rf /var/lib/apt/lists/*
WORKDIR /src
COPY . .
RUN dotnet publish -c Release -r linux-x64 --self-contained true \
    -p:Features= -p:UseRuntimeAsync=false -o /app

FROM mcr.microsoft.com/dotnet/runtime-deps:11.0.1-resolute
ENV ASPNETCORE_URLS=http://+:8080
WORKDIR /app
COPY --from=build /app/BenchmarkAotApi .
ENTRYPOINT ["./BenchmarkAotApi"]
