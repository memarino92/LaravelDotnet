<?php
require $argv[3];
$source=(new ReflectionClass(League\Uri\UriScheme::class))->getFileName();
if (hash_file('sha256',$source) !== hash_file('sha256',$argv[1].'/UriScheme.php')) throw new RuntimeException('Installed URI schemes differ from pin.');
$schemes=[];
foreach (League\Uri\UriScheme::cases() as $scheme) $schemes[$scheme->value]=['port'=>$scheme->port(),'type'=>$scheme->type()->name,'special'=>$scheme->isWhatWgSpecial()];
file_put_contents($argv[2],json_encode($schemes,JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
