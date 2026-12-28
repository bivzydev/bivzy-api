FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
WORKDIR /src

COPY Bivzy.Api.sln ./
COPY src/Bivzy.Api/Bivzy.Api.csproj src/Bivzy.Api/
COPY tests/Bivzy.Api.Tests/Bivzy.Api.Tests.csproj tests/Bivzy.Api.Tests/
RUN dotnet restore Bivzy.Api.sln

COPY src/Bivzy.Api/ src/Bivzy.Api/
COPY tests/Bivzy.Api.Tests/ tests/Bivzy.Api.Tests/
RUN dotnet publish src/Bivzy.Api/Bivzy.Api.csproj \
    --configuration Release \
    --no-restore \
    --output /app/publish

FROM mcr.microsoft.com/dotnet/aspnet:11.0 AS runtime
WORKDIR /app
COPY --from=build /app/publish .
RUN mkdir -p /app/App_Data

ENV ASPNETCORE_URLS=http://+:10000
EXPOSE 10000

ENTRYPOINT ["dotnet", "Bivzy.Api.dll"]
