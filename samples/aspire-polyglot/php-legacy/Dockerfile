FROM docker.io/library/composer@sha256:00c34bf107ea859ce808b598ac1edad6ad3879136fc4425c8c8ab3cfb45b1b83 AS dependencies

WORKDIR /app
COPY composer.json composer.lock ./
COPY src ./src
RUN composer install \
    --no-dev \
    --no-interaction \
    --no-progress \
    --optimize-autoloader

FROM docker.io/library/php@sha256:e33c9c494e41d56e18c4e9609b98dbdeac68682916cd7d2917582492a6e15618

WORKDIR /app
COPY --from=dependencies /app/vendor ./vendor
COPY public ./public
COPY src ./src

EXPOSE 8080
CMD ["php", "-S", "0.0.0.0:8080", "-t", "public"]
