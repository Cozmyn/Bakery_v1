# Simulator/non-hardware Edge container.
# Production Ruler/Inspector acquisition should run as a Windows service on the
# industrial Edge PC unless the SICK SDK, GenTL producer and isolated NIC access are
# explicitly validated inside the container runtime.
FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS base
WORKDIR /app
EXPOSE 8090

FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src
COPY ["Bakery.Acquisition.Edge.csproj", "."]
RUN dotnet restore "Bakery.Acquisition.Edge.csproj"
COPY . .
RUN dotnet publish "Bakery.Acquisition.Edge.csproj" -c Release -o /app/publish --self-contained false

FROM base AS final
WORKDIR /app
COPY --from=build /app/publish .
VOLUME ["/data/raw-ring"]
ENV ASPNETCORE_URLS=http://+:8090
ENTRYPOINT ["dotnet", "Bakery.Acquisition.Edge.dll"]
