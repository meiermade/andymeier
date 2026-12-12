FROM --platform=$BUILDPLATFORM node:24.11.1-alpine AS browser-builder

WORKDIR /app/src/Blog
COPY src/Blog/package.json src/Blog/package-lock.json ./
RUN npm ci --ignore-scripts
COPY src/Blog/Client Client
COPY src/Blog/Components Components
COPY src/Blog/src src
COPY src/Blog/input.css src/Blog/tsconfig.json ./
RUN npm run check \
    && npm test \
    && npm run build

FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:11.0-resolute AS builder

WORKDIR /app

# restore tools
COPY .config .config
RUN dotnet tool restore

# install F# dependencies
COPY paket.dependencies paket.lock ./
RUN dotnet paket install && dotnet paket restore

# copy projects and the single npm-built asset set
COPY src src
COPY --from=browser-builder /app/src/Blog/wwwroot/ src/Blog/wwwroot/
COPY fake.sh .
RUN chmod +x ./fake.sh

# publish the server without rebuilding assets
RUN SKIP_BROWSER_BUILD=true ./fake.sh Publish

FROM mcr.microsoft.com/dotnet/aspnet:11.0-resolute-chiseled-extra AS runner

WORKDIR /app

COPY --from=builder /app/src/Blog/out .

ENTRYPOINT ["dotnet", "Blog.dll"]
