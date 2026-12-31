<?php
namespace LaravelDotnetReference;
$uriHookReplay=true; $uriIdentifierReplay=true;
require __DIR__.'/export-uri-query-interactions.php';
if (hash_file('sha256',(new \ReflectionClass(\Illuminate\Http\RedirectResponse::class))->getFileName()) !== hash_file('sha256',$argv[1].'/RedirectResponse.php')) throw new \RuntimeException('Installed Laravel redirect source differs from pin.');
if (\Composer\InstalledVersions::getReference('symfony/http-foundation') !== $manifest['dependencies']['symfony-http-foundation']['commit'] || hash_file('sha256',(new \ReflectionClass(\Symfony\Component\HttpFoundation\RedirectResponse::class))->getFileName()) !== $manifest['dependencies']['symfony-http-foundation']['files']['RedirectResponse.php']) throw new \RuntimeException('Installed Symfony redirect source differs from pin.');
$cases=[]; $events=[]; $hookAssertions=[];
(new \Illuminate\Tests\Support\SupportUriTest)->test_macroable();
$cases[]=['kind'=>'macro','source'=>'test_macroable','events'=>$events,'assertions'=>$hookAssertions];
\Illuminate\Support\Uri::flushMacros();
$inputs=["https://example.com/?q=O'Reilly&x=one",'','/','/relative?x=1&y=two#fragment','https://example.com/','https://example.com/?x=%FF','https://example.com/?a=1&b=2','https://example.com/path?x=one+two#f','https://example.com/?x=%22%27%3C%3E','https://example.com/é?x=😀','https://user:pass@example.com:8080/a?x=1#f',"https://example.com/a\xff"];
foreach ($inputs as $input) {
    $uri=\Illuminate\Support\Uri::of($input);
    try {
        $response=$uri->toResponse(null);
        $cases[]=['kind'=>'response','input'=>base64_encode($input),'status'=>$response->getStatusCode(),'location'=>base64_encode($response->headers->get('Location')),'contentType'=>$response->headers->get('Content-Type'),'cacheControl'=>$response->headers->get('Cache-Control'),'content'=>base64_encode($response->getContent())];
    } catch (\Throwable $error) { $cases[]=['kind'=>'response','input'=>base64_encode($input),'error'=>get_class($error)]; }
    foreach ([[],['extra'],[null,true,123],['first','second'],[['key'=>'value']]] as $arguments) {
        $calls=[];
        \Symfony\Component\VarDumper\VarDumper::setHandler(function ($value,$label) use (&$calls) { $calls[]=['value'=>native($value),'label'=>$label]; });
        $same=$uri->dump(...$arguments) === $uri;
        $cases[]=['kind'=>'dump','input'=>base64_encode($input),'arguments'=>array_map(native(...),$arguments),'calls'=>$calls,'same'=>$same];
    }
    foreach (['','/changed','//nested/path','é space'] as $path) {
        \Illuminate\Support\Uri::macro('pathMacro',function ($path) { return $this->withPath($path); });
        $result=$uri->pathMacro($path);
        $cases[]=['kind'=>'macro-path','input'=>base64_encode($input),'path'=>base64_encode($path),'value'=>base64_encode($result->value()),'original'=>base64_encode($uri->value())];
    }
}
\Illuminate\Support\Uri::flushMacros(); \Symfony\Component\VarDumper\VarDumper::setHandler(null);
file_put_contents($argv[2],json_encode(['originalMethods'=>['test_macroable'],'cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
