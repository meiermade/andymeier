FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:11.0-resolute AS build
WORKDIR /app
COPY .config .config
COPY paket.dependencies paket.lock ./
RUN dotnet tool restore && dotnet paket restore
COPY src/Domain src/Domain
COPY src/Application src/Application
COPY src/Admin src/Admin
RUN dotnet publish src/Admin/Admin.fsproj -c Release --no-self-contained -p:UseAppHost=false -o /out

FROM mcr.microsoft.com/dotnet/aspnet:11.0-resolute-chiseled-extra
WORKDIR /app
COPY --from=build /out .
USER $APP_UID
ENTRYPOINT ["dotnet", "Admin.dll"]
