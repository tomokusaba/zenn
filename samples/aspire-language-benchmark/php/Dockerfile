FROM php:8.6.1-cli-bookworm
RUN apt-get update \
 && apt-get install -y --no-install-recommends curl libpq-dev \
 && docker-php-ext-install pdo_pgsql \
 && curl -fsSLo /opentelemetry.tgz https://pecl.php.net/get/opentelemetry-1.5.0.tgz \
 && mkdir /opentelemetry \
 && tar -xzf /opentelemetry.tgz -C /opentelemetry --strip-components=1 \
 && cd /opentelemetry \
 && phpize \
 && ./configure \
 && make -j"$(nproc)" \
 && make install \
 && docker-php-ext-enable opentelemetry \
 && apt-get purge -y --auto-remove curl libpq-dev \
 && apt-get install -y --no-install-recommends libpq5 \
 && rm -rf /opentelemetry /opentelemetry.tgz \
 && rm -rf /var/lib/apt/lists/*
ENV OTEL_PHP_AUTOLOAD_ENABLED=true
WORKDIR /app
COPY public public
CMD ["php","-S","0.0.0.0:8080","-t","public","public/index.php"]
