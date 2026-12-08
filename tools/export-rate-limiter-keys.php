<?php
declare(strict_types=1);

// The pure key transformation needs neither a cache instance nor the support traits.
namespace Illuminate\Support { trait InteractsWithTime {} }
namespace Illuminate\Support\Traits { trait Macroable {} }
namespace {
    require $argv[1].'/RateLimiter.php';
    $limiter = (new ReflectionClass(Illuminate\Cache\RateLimiter::class))->newInstanceWithoutConstructor();
    $mapping = [];
    foreach (get_html_translation_table(HTML_ENTITIES, ENT_QUOTES | ENT_HTML401, 'UTF-8') as $char => $entity) {
        $mapping[$char] = $limiter->cleanRateLimiterKey($char);
    }
    ksort($mapping, SORT_STRING);
    file_put_contents($argv[2], json_encode($mapping, JSON_PRETTY_PRINT | JSON_THROW_ON_ERROR)."\n");
}
