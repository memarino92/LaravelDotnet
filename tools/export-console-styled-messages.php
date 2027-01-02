<?php
require $argv[3];
if(PHP_VERSION!=='8.4.29') throw new RuntimeException('Pinned PHP required.');
set_error_handler(static function(int $severity,string $message,string $file,int $line): never {throw new ErrorException($message,0,$severity,$file,$line);});
$spec=json_decode(file_get_contents(__DIR__.'/reference-framework/suites.json'),true,flags:JSON_THROW_ON_ERROR)['console-styled-messages'];
if(hash_file('sha256',$argv[1].'/SymfonyStyleTest.php')!==$spec['files']['Tests/Style/SymfonyStyleTest.php']) throw new RuntimeException('Original style tests changed.');
foreach($spec['runtimeFiles'] as $file=>$hash) if(hash_file('sha256',__DIR__.'/reference-framework/vendor/'.$file)!==$hash) throw new RuntimeException('Pinned style runtime changed: '.$file);
Symfony\Component\Console\Terminal::setColorMode(Symfony\Component\Console\Output\AnsiColorMode::Ansi4);
putenv('TERMINAL_EMULATOR');putenv('KONSOLE_VERSION');putenv('IDEA_INITIAL_DIRECTORY');
$encode=static function($value) use(&$encode) {return is_string($value)?base64_encode($value):(is_array($value)?array_map($encode,$value):$value);};
$file=fopen($argv[2],'wb');fwrite($file,"{\"cases\":[\n");$first=true;
$emit=static function(array $steps,int $width=80,bool $decorated=false,int $verbosity=32) use($file,&$first,$encode): void {
    putenv('COLUMNS='.$width);
    $buffer=new Symfony\Component\Console\Output\BufferedOutput($verbosity,$decorated);
    $output=new Illuminate\Console\OutputStyle(new Symfony\Component\Console\Input\ArrayInput([]),$buffer);
    foreach($steps as [$operation,$arguments]) $output->{$operation}(...$arguments);
    $row=['width'=>$width,'decorated'=>$decorated,'verbosity'=>$verbosity,'windows'=>PHP_OS_FAMILY==='Windows','newline'=>PHP_EOL,'steps'=>array_map(static fn($step)=>['operation'=>$step[0],'arguments'=>$encode($step[1])],$steps),'output'=>base64_encode($buffer->fetch()),'count'=>$output->newLinesWritten(),'written'=>$output->newLineWritten()];
    fwrite($file,($first?'':",\n").json_encode($row,JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR));$first=false;
};
try {
    $operations=['title','section','text','listing','comment','success','error','warning','note','info','caution','outlineSuccess','outlineError','outlineWarning','outlineNote','outlineInfo','outlineCaution'];
    $messages=['','Ready','<info>literal</info> [value]','one'."\r\n".'two',str_repeat('日本語のエラーメッセージ',6),'👩‍💻 é 🇵🇱',str_repeat('a',114).'\\b',"first\n  nested\n\nsecond",'https://example.com/a/very/long/path end',"Cannot read \xB3 file",[],['first','second'],["first\n     * nested\n",'second']];
    foreach($operations as $operation) foreach($messages as $message) foreach([0,20,40,80,121,200] as $width) foreach([false,true] as $decorated) {
        if(in_array($operation,['title','section'],true)&&!is_string($message)) continue;
        if($operation==='listing') $message=is_array($message)?$message:[$message];
        $emit([[$operation,[$message]]],$width,$decorated);
    }
    foreach([false,true] as $decorated) foreach([null,'','CUSTOM'] as $type) foreach([null,'','0','fg=white;bg=blue'] as $style) foreach(['',' ',' § ','<info> > </info>'] as $prefix) foreach([false,true] as $padding) foreach([false,true] as $escape) {
        $emit([['block',[["first <info>value</info>","second\\"],$type,$style,$prefix,$padding,$escape]]],40,$decorated);
    }
    foreach([false,true] as $decorated) foreach([null,'','CUSTOM'] as $type) foreach([null,'fg=cyan'] as $style) foreach([false,true] as $padding) foreach([false,true] as $escape) $emit([['outlineBlock',[["first <info>value</info>","second\\"],$type,$style,$padding,$escape]]],40,$decorated);
    foreach(['',"prefix","prefix\n","prefix\n\n",'<info>green</info>'] as $prefix) foreach([8,16,32,64,256] as $verbosity) foreach(['text','listing','section','title','error','outlineInfo'] as $operation) {
        $argument=$operation==='listing'?['body']: 'body';
        $emit([['write',[$prefix]],[$operation,[$argument]],['setVerbosity',[32]],['text',['after']],['section',['done']]],80,true,$verbosity);
    }
    $emit([['title',["ab\n<info>日本語</info>\rthird"]],['section',["a\r\nbbbb"]],['listing',[["first\n  nested\n\nsecond",'third']]],['text',[['one','two']]],['success',['Done']]]);
    fwrite($file,"\n]}\n");
} finally {fclose($file);}
