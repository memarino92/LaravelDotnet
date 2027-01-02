<?php
require $argv[3];
if (PHP_VERSION!=='8.4.29') throw new RuntimeException('Pinned PHP required.');
$manifest=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR);
foreach ($manifest['fixtures']['console-width-data']['files'] as $file=>$hash) if (hash_file('sha256',$argv[1].'/'.basename($file))!==$hash) throw new RuntimeException('Pinned width source changed.');
$regex=(new ReflectionClass(Symfony\Component\String\AbstractUnicodeString::class))->getConstant('EMOJI_REGEX');
$emoji=[]; $start=null; $last=null;
for($code=0;$code<=0x10ffff;$code++) {
    $matches=($code<0xd800 || $code>0xdfff) && preg_match($regex,mb_chr($code,'UTF-8'))===1;
    if ($matches && $start===null) $start=$code;
    if (!$matches && $start!==null) { $emoji[]=[$start,$code-1]; $start=null; }
}
if ($start!==null) $emoji[]=[$start,0x10ffff];
file_put_contents($argv[2],json_encode(['reference'=>'Pinned Symfony String Unicode 18.0 width tables and exact pinned PHP emoji predicate.','zero'=>require $argv[1].'/wcswidth_table_zero.php','wide'=>require $argv[1].'/wcswidth_table_wide.php','emoji'=>$emoji],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
