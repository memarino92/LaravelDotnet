<?php
require $argv[3];
if(PHP_VERSION!=='8.4.29') throw new RuntimeException('Pinned PHP required.');
set_error_handler(static function(int $severity,string $message,string $file,int $line): never {throw new ErrorException($message,0,$severity,$file,$line);});
$spec=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR)['fixtures']['console-formatter-helper'];
if(hash_file('sha256',$argv[1].'/FormatterHelperTest.php')!==$spec['files']['Tests/Helper/FormatterHelperTest.php']) throw new RuntimeException('Original formatter helper tests changed.');
foreach($spec['runtimeFiles'] as $path=>$hash) if(hash_file('sha256',__DIR__.'/reference-framework/vendor/'.$path)!==$hash) throw new RuntimeException('Pinned formatter runtime changed: '.$path);
Symfony\Component\Console\Terminal::setColorMode(Symfony\Component\Console\Output\AnsiColorMode::Ansi4);
putenv('TERMINAL_EMULATOR');putenv('KONSOLE_VERSION');putenv('IDEA_INITIAL_DIRECTORY');
$helper=new Symfony\Component\Console\Helper\FormatterHelper();$cases=[];
$emit=static function(string $operation,array $arguments)use($helper,&$cases):void {
    $text=$helper->{$operation}(...$arguments);$plain=new Symfony\Component\Console\Formatter\OutputFormatter(false);$decorated=new Symfony\Component\Console\Formatter\OutputFormatter(true);
    $cases[]=['operation'=>$operation,'arguments'=>$arguments,'markup'=>$text,'plain'=>$plain->format($text),'decorated'=>$decorated->format($text)];
};
$messages=['','Some text to display','Du texte à afficher','表示するテキスト','zażółć gęślą jaźń','👩‍💻 é 🇵🇱','<info>some info</info>',"tail\\","first\nsecond","first\r\nsecond","a\tb","a\0b"];
foreach($messages as $message) foreach(['info','error','','fg=cyan;options=bold'] as $style) {
    $emit('formatSection',['cli',$message,$style]);
    foreach([false,true] as $large) {$emit('formatBlock',[$message,$style,$large]);$emit('formatBlock',[[$message,'short'],$style,$large]);}
}
foreach([false,true] as $large) $emit('formatBlock',[[],'error',$large]);
foreach($messages as $message) foreach([-100,-5,-1,0,1,2,4,5,12,16,20,100] as $length) foreach(['...','!','','日本','👩‍💻'] as $suffix) $emit('truncate',[$message,$length,$suffix]);
file_put_contents($argv[2],json_encode(['cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_UNESCAPED_UNICODE|JSON_THROW_ON_ERROR)."\n");
