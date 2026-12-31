FROM mcr.microsoft.com/dotnet/sdk:11.0.101-resolute AS npgsql-build
ARG RUNTIME_ASYNC=off
WORKDIR /npgsql
RUN git clone --depth 1 --branch v10.0.0 https://github.com/npgsql/npgsql.git . \
  && test "$(git rev-parse HEAD)" = "a18021849f244716d3b68eefd705677f131f9ace" \
  && sed -i 's#<TargetFrameworks>net8.0;net9.0;net10.0</TargetFrameworks>#<TargetFrameworks>net11.0</TargetFrameworks>#' src/Npgsql/Npgsql.csproj
RUN if [ "$RUNTIME_ASYNC" = "on" ]; then \
      dotnet publish src/Npgsql/Npgsql.csproj -c Release -f net11.0 \
        -p:Features=runtime-async=on -p:TreatWarningsAsErrors=false \
        -p:NuGetAudit=false -p:NoWarn=NPG9001%3BNPG9002%3BNPG9003%3BNU1510%3BNU1604 \
        -o /npgsql-out; \
    else \
      dotnet publish src/Npgsql/Npgsql.csproj -c Release -f net11.0 \
        -p:UseRuntimeAsync=false -p:TreatWarningsAsErrors=false \
        -p:NuGetAudit=false -p:NoWarn=NPG9001%3BNPG9002%3BNPG9003%3BNU1510%3BNU1604 \
        -o /npgsql-out; \
    fi

FROM mcr.microsoft.com/dotnet/sdk:11.0.101-resolute AS build
ARG RUNTIME_ASYNC=off
WORKDIR /src
COPY . .
RUN dotnet publish -c Release -p:RuntimeAsyncMode=${RUNTIME_ASYNC} -o /app --no-self-contained

FROM mcr.microsoft.com/dotnet/aspnet:11.0.1-resolute
ENV ASPNETCORE_URLS=http://+:8080
WORKDIR /app
COPY --from=build /app .
COPY --from=npgsql-build /npgsql-out/Npgsql.dll .
ENTRYPOINT ["dotnet", "BenchmarkApi.dll"]
