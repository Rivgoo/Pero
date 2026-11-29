import { EngineClient } from '../../core/services/EngineClient';
import { AnalyzeResponse, UserLexiconResponse } from '../../shared/contracts';

export class Bridge {
  static checkText(text: string): Promise<AnalyzeResponse> {
    return EngineClient.analyzeText(text);
  }

  static addWordToUserLexicon(word: string): Promise<UserLexiconResponse> {
    return EngineClient.addWordToUserLexicon(word);
  }
}
