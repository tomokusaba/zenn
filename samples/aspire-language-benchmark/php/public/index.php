<?php
declare(strict_types=1);

$path = parse_url($_SERVER['REQUEST_URI'] ?? '/', PHP_URL_PATH);
header('Content-Type: text/plain; charset=utf-8');
if ($path === '/') {
    echo 'Hello World!';
    exit;
}
if ($path === '/health') {
    echo 'ok';
    exit;
}
if ($path === '/db-read') {
    $connection = getenv('ConnectionStrings__benchmarkdb');
    $parts = parse_url($connection);
    if ($parts !== false && isset($parts['scheme']) && str_starts_with($parts['scheme'], 'postgres')) {
        $settings = [
            'Host' => $parts['host'],
            'Port' => (string) ($parts['port'] ?? 5432),
            'Username' => urldecode($parts['user'] ?? ''),
            'Password' => urldecode($parts['pass'] ?? ''),
            'Database' => ltrim($parts['path'] ?? '', '/'),
        ];
    } else {
        $settings = [];
        foreach (explode(';', $connection) as $item) {
            if (str_contains($item, '=')) {
                [$key, $value] = explode('=', $item, 2);
                $settings[$key] = $value;
            }
        }
    }
    $pdo = new PDO(sprintf(
        'pgsql:host=%s;port=%s;dbname=%s',
        $settings['Host'],
        $settings['Port'] ?? '5432',
        $settings['Database']
    ), $settings['Username'], $settings['Password']);
    echo $pdo->query("SELECT 'Hello World!'::text")->fetchColumn();
    exit;
}
http_response_code(404);
echo 'not found';
